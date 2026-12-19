using Hangfire;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRunningRefreshRuns;
using ParkingTracker.RefreshJobs.Features.Availability;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The work the jobs host does before it serves anything (architecture 5.6, ADR-0035), in this order: the runs left
///              running by a host that stopped become abandoned, the coverage areas are seeded, the reference data seed files are
///              published when their source has no snapshot (ADR-0043), and the recurring jobs are synchronized with the
///              schedules of the areas, which also builds the Hangfire storage and so installs or upgrades its schema, and one full
///              rebuild of the availability segments is queued when none is stored (first deploy). It must be
///              the first hosted service of the host: its start finishes before the Hangfire server starts, so a run that Hangfire
///              queues again is never abandoned by mistake. Any failure stops the host with a non-zero exit code, so the restart
///              policy retries and the deploy gate sees no heartbeat.
/// </summary>
public sealed partial class StartupWorkService : IHostedService
{
	#region Fields
	/// <summary>
	/// Opens one scope per command.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// Publishes the reference data seed files.
	/// </summary>
	private readonly ReferenceDataSeeder referenceData;

	/// <summary>
	/// Registers the recurring jobs.
	/// </summary>
	private readonly RecurringJobSynchronizer synchronizer;

	/// <summary>
	/// Enqueues the first rebuild of the availability segments.
	/// </summary>
	private readonly IBackgroundJobClient client;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<StartupWorkService> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StartupWorkService"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens one scope per command.</param>
	/// <param name="referenceData">Publishes the reference data seed files.</param>
	/// <param name="synchronizer">Registers the recurring jobs.</param>
	/// <param name="client">Enqueues the first rebuild of the availability segments.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public StartupWorkService(
		IServiceScopeFactory scopeFactory,
		ReferenceDataSeeder referenceData,
		RecurringJobSynchronizer synchronizer,
		IBackgroundJobClient client,
		ILogger<StartupWorkService> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(referenceData);
		ArgumentNullException.ThrowIfNull(synchronizer);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.referenceData = referenceData;
		this.synchronizer = synchronizer;
		this.client = client;
		this.logger = logger;
	}
	#endregion

	#region IHostedService Implementation
	/// <inheritdoc />
	/// <exception cref="InvalidOperationException">A step of the start-up work failed.</exception>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		var abandoned = await SendAsync(new AbandonRunningRefreshRunsCommand(), "abandon the runs left running", cancellationToken).ConfigureAwait(false); // not-user-text: diagnostic of the jobs host, logged and never shown
		var created = await SendAsync(new EnsureCoverageAreasCommand(SeededCoverageAreas.All), "seed the coverage areas", cancellationToken).ConfigureAwait(false); // not-user-text: diagnostic of the jobs host, logged and never shown
		var seeded = await referenceData.SeedAsync(cancellationToken).ConfigureAwait(false);
		var registered = await synchronizer.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
		var rebuildQueued = await EnqueueFirstSegmentRebuildAsync(cancellationToken).ConfigureAwait(false);
		LogDone(abandoned, created, seeded, registered.Count, rebuildQueued);
	}

	/// <inheritdoc />
	public Task StopAsync(CancellationToken cancellationToken)
	{
		return Task.CompletedTask;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Queues one full rebuild of the availability segments when none is stored yet (the first deploy), without waiting for it: the job
	/// runs once the Hangfire server starts, so the start-up is not delayed.
	/// </summary>
	/// <param name="cancellationToken">Cancels the check.</param>
	/// <returns><see langword="true"/> when a rebuild was queued.</returns>
	private async Task<bool> EnqueueFirstSegmentRebuildAsync(CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			if (await scope.ServiceProvider.GetRequiredService<IAvailabilitySegmentStore>().AnySegmentAsync(cancellationToken).ConfigureAwait(false))
			{
				return false;
			}
		}

		_ = client.Enqueue<AvailabilitySegmentsJob>(job => job.RunAsync(null, CancellationToken.None));
		return true;
	}

	/// <summary>
	/// Sends one command in a scope of its own and turns a failure into an exception.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="step">What the command does, for the message.</param>
	/// <param name="cancellationToken">Cancels the command.</param>
	/// <returns>The count the command answers.</returns>
	/// <exception cref="InvalidOperationException">The command failed.</exception>
	private async Task<int> SendAsync(ICommand<int> command, string step, CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, cancellationToken).ConfigureAwait(false);
			return result.IsFailure
				? throw new InvalidOperationException($"The start-up work could not {step}: {result.Error.Code}")
				: result.Value;
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs the end of the start-up work.
	/// </summary>
	/// <param name="abandoned">The number of runs abandoned.</param>
	/// <param name="created">The number of areas created.</param>
	/// <param name="seeded">The number of reference data sources seeded.</param>
	/// <param name="recurringJobs">The number of recurring jobs registered.</param>
	/// <param name="rebuildQueued">Whether the first rebuild of the availability segments was queued.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Start-up work done: {Abandoned} runs abandoned, {Created} areas created, {Seeded} reference sources seeded, {RecurringJobs} recurring jobs registered, segment rebuild queued: {RebuildQueued}")]
	private partial void LogDone(int abandoned, int created, int seeded, int recurringJobs, bool rebuildQueued);
	#endregion
}
