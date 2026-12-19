using Hangfire;
using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Queries.GetRefreshSchedules;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.RefreshJobs.Features.Availability;
using ParkingTracker.RefreshJobs.Features.Cleanup;
using ParkingTracker.RefreshJobs.Features.Heartbeat;
using ParkingTracker.RefreshJobs.Features.Hosting;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes the recurring jobs of Hangfire match the schedules of the coverage areas (architecture 5.6) at start-up: it
///              registers every enabled schedule that <see cref="RecurringJobCatalog"/> serves, in Europe/Brussels time, plus the
///              cleanup, the hourly clean-up of the availability counters, the rebuild of the availability segments and the heartbeat, and removes every other recurring job, including the one of a schedule that is switched off.
///              A schedule the catalog does not serve yet, such as a municipality, is skipped. Changing a schedule at run time belongs
///              to the admin pull request.
/// </summary>
public sealed partial class RecurringJobSynchronizer
{
	#region Constants
	/// <summary>
	/// The set of the Hangfire storage that lists the identifiers of the recurring jobs.
	/// </summary>
	private const string RecurringJobsSet = "recurring-jobs";
	#endregion

	#region Fields
	/// <summary>
	/// Opens a scope for the query.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// Registers and removes the recurring jobs.
	/// </summary>
	private readonly IRecurringJobManager recurringJobs;

	/// <summary>
	/// The Hangfire storage, which lists the recurring jobs.
	/// </summary>
	private readonly JobStorage storage;

	/// <summary>
	/// The settings of the host.
	/// </summary>
	private readonly IOptions<RefreshJobsOptions> options;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<RecurringJobSynchronizer> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RecurringJobSynchronizer"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens a scope for the query.</param>
	/// <param name="recurringJobs">Registers and removes the recurring jobs.</param>
	/// <param name="storage">The Hangfire storage.</param>
	/// <param name="options">The settings of the host.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RecurringJobSynchronizer(
		IServiceScopeFactory scopeFactory,
		IRecurringJobManager recurringJobs,
		JobStorage storage,
		IOptions<RefreshJobsOptions> options,
		ILogger<RecurringJobSynchronizer> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(recurringJobs);
		ArgumentNullException.ThrowIfNull(storage);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.recurringJobs = recurringJobs;
		this.storage = storage;
		this.options = options;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the wanted recurring jobs and removes the others.
	/// </summary>
	/// <param name="cancellationToken">Cancels the query.</param>
	/// <returns>A task with the identifiers of the recurring jobs that are registered.</returns>
	/// <exception cref="InvalidOperationException">The schedules could not be read.</exception>
	public async Task<IReadOnlyList<string>> SynchronizeAsync(CancellationToken cancellationToken)
	{
		var schedules = await ReadSchedulesAsync(cancellationToken).ConfigureAwait(false);
		var timeZone = new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById(RefreshSchedule.TimeZoneId) };
		var wanted = new List<string>();
		foreach (var entry in schedules.Where(entry => entry.Enabled))
		{
			if (RecurringJobCatalog.Find(entry.AreaCode, entry.Job) is { } registration)
			{
				// The id stays wanted when its cron is refused, so the registration made earlier keeps running instead of being removed.
				wanted.Add(registration.Id);
				TryRegister(registration, entry, timeZone);
			}
		}

		recurringJobs.AddOrUpdate<SnapshotCleanupJob>(SnapshotCleanupJob.RecurringJobId, job => job.RunAsync(CancellationToken.None), options.Value.CleanupCron, timeZone);
		recurringJobs.AddOrUpdate<HeartbeatJob>(HeartbeatJob.RecurringJobId, job => job.RunAsync(CancellationToken.None), options.Value.HeartbeatCron, timeZone);
		recurringJobs.AddOrUpdate<AvailabilitySegmentsJob>(AvailabilitySegmentsJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), options.Value.AvailabilitySegmentsCron, timeZone);
		recurringJobs.AddOrUpdate<AvailabilityCleanupJob>(AvailabilityCleanupJob.RecurringJobId, job => job.RunAsync(CancellationToken.None), options.Value.AvailabilityCleanupCron, timeZone);
		wanted.Add(SnapshotCleanupJob.RecurringJobId);
		wanted.Add(AvailabilityCleanupJob.RecurringJobId);
		wanted.Add(AvailabilitySegmentsJob.RecurringJobId);
		wanted.Add(HeartbeatJob.RecurringJobId);
		RemoveOthers(wanted);
		LogSynchronized(wanted.Count);
		return wanted;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers one schedule; a stored cron that Hangfire refuses is logged and skipped, so one bad row never blocks the others.
	/// </summary>
	/// <param name="registration">The registration of the job.</param>
	/// <param name="entry">The stored schedule.</param>
	/// <param name="timeZone">The options with the time zone.</param>
	private void TryRegister(RecurringJobRegistration registration, ParkingTracker.Backend.Application.Features.CoverageAreas.Models.RefreshScheduleEntry entry, RecurringJobOptions timeZone)
	{
#pragma warning disable CA1031 // Hangfire reports a bad expression with its own exception types; any of them is one bad row.
		try
		{
			registration.AddOrUpdate(recurringJobs, entry.Cron, timeZone);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			LogScheduleRefused(entry.AreaCode, entry.Job.ToString(), entry.Cron, exception);
		}
#pragma warning restore CA1031
	}

	/// <summary>
	/// Reads the schedules of every area in a scope of its own.
	/// </summary>
	/// <param name="cancellationToken">Cancels the query.</param>
	/// <returns>The schedules.</returns>
	/// <exception cref="InvalidOperationException">The query failed.</exception>
	private async Task<IReadOnlyList<ParkingTracker.Backend.Application.Features.CoverageAreas.Models.RefreshScheduleEntry>> ReadSchedulesAsync(CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new GetRefreshSchedulesQuery(), cancellationToken).ConfigureAwait(false);
			return result.IsFailure
				? throw new InvalidOperationException($"The start-up work could not read the schedules: {result.Error.Code}")
				: result.Value;
		}
	}

	/// <summary>
	/// Removes every recurring job that is not wanted.
	/// </summary>
	/// <param name="wanted">The identifiers to keep.</param>
	private void RemoveOthers(IReadOnlyCollection<string> wanted)
	{
		using var connection = storage.GetConnection();
		foreach (var id in connection.GetAllItemsFromSet(RecurringJobsSet).Where(id => !wanted.Contains(id, StringComparer.Ordinal)))
		{
			recurringJobs.RemoveIfExists(id);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a stored schedule that Hangfire refused.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="job">The job.</param>
	/// <param name="cron">The stored cron expression.</param>
	/// <param name="exception">The refusal.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The schedule of {Area}/{Job} was refused and skipped: '{Cron}'")]
	private partial void LogScheduleRefused(string area, string job, string cron, Exception exception);

	/// <summary>
	/// Logs the end of the synchronization.
	/// </summary>
	/// <param name="count">The number of recurring jobs registered.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Recurring jobs synchronized: {Count} registered")]
	private partial void LogSynchronized(int count);
	#endregion
}
