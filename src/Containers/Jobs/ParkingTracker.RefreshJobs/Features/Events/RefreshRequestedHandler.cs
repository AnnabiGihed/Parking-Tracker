using System.Text.Json;
using Hangfire;
using Hangfire.States;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Application.Abstractions.Messaging;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using Pivot.Framework.Application.Abstractions.Messaging.Events;

namespace ParkingTracker.RefreshJobs.Features.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Starts the run an administrator requested (architecture 5.5). The outbox drain dispatches the <see cref="RefreshRequestedDomainEvent"/> the API
///              wrote; the handler enqueues the matching Hangfire job once, marked manual so its run records <see cref="RunTrigger.Manual"/>.
///              It throws when the area and job have no recurring job or the job cannot be created, so the drain retries the message and
///              finally dead-letters it; a domain event handler cannot report a failure any other way.
/// </summary>
public sealed class RefreshRequestedHandler : INotificationHandler<DomainEventNotification<RefreshRequestedDomainEvent>>
{
	#region Constants
	/// <summary>
	/// How long the job waits in the scheduled state while its manual marker is stored; it is enqueued at once afterwards.
	/// </summary>
	private static readonly TimeSpan HoldDelay = TimeSpan.FromHours(1);
	#endregion

	#region Fields
	/// <summary>
	/// Creates the Hangfire job.
	/// </summary>
	private readonly IBackgroundJobClient client;

	/// <summary>
	/// The Hangfire storage, where the manual marker of the job is stored.
	/// </summary>
	private readonly JobStorage storage;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRequestedHandler"/> class.
	/// </summary>
	/// <param name="client">Creates the Hangfire job.</param>
	/// <param name="storage">The Hangfire storage.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RefreshRequestedHandler(IBackgroundJobClient client, JobStorage storage)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(storage);
		this.client = client;
		this.storage = storage;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	/// <exception cref="InvalidOperationException">The area and job have no refresh job, or the job could not be created.</exception>
	public Task Handle(DomainEventNotification<RefreshRequestedDomainEvent> notification, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(notification);
		var domainEvent = notification.DomainEvent;
		if (!Enum.TryParse<RefreshJob>(domainEvent.Job, ignoreCase: false, out var job)
			|| RecurringJobCatalog.Find(domainEvent.AreaCode, job) is not { } registration)
		{
			throw new InvalidOperationException($"No refresh job serves {domainEvent.AreaCode}/{domainEvent.Job}.");
		}

		var jobId = registration.CreateScheduled(client, HoldDelay);
		try
		{
			using (var connection = storage.GetConnection())
			{
				connection.SetJobParameter(jobId, RefreshJobRunner.ManualParameter, JsonSerializer.Serialize(bool.TrueString));
			}

			if (!client.ChangeState(jobId, new EnqueuedState(), ScheduledState.StateName))
			{
				throw new InvalidOperationException($"The refresh job {jobId} of {domainEvent.AreaCode}/{domainEvent.Job} could not be enqueued.");
			}
		}
		catch
		{
			// The job created above would otherwise wait in the scheduled state and run an hour later, while the retry of this event creates another.
			DeleteQuietly(jobId);
			throw;
		}

		return Task.CompletedTask;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Deletes a job that was created for a request that failed; a failure of the deletion is ignored, so the first failure is the one reported.
	/// </summary>
	/// <param name="jobId">The identifier of the job.</param>
	private void DeleteQuietly(string jobId)
	{
#pragma warning disable CA1031 // Best effort: the failure that is being reported matters more than a failed clean-up.
		try
		{
			_ = client.ChangeState(jobId, new DeletedState(), null);
		}
		catch (Exception)
		{
			// Ignored on purpose, see above.
		}
#pragma warning restore CA1031
	}
	#endregion
}
