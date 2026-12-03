using ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRunningRefreshRuns;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The work the jobs host does before it serves anything (architecture 5.6, ADR-0035), in this order: the runs left
///              running by a host that stopped become abandoned, the pilot coverage areas are seeded, and the recurring jobs are
///              synchronized with the schedules of the areas, which also builds the Hangfire storage and so installs or upgrades its
///              schema. It must be the first
///              hosted service of the host: its start finishes before the Hangfire server starts, so a run that Hangfire queues
///              again is never abandoned by mistake. Any failure stops the host with a non-zero exit code, so the restart policy
///              retries and the deploy gate sees no heartbeat.
/// </summary>
public sealed partial class StartupWorkService : IHostedService
{
	#region Fields
	/// <summary>
	/// Opens one scope per command.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// Registers the recurring jobs.
	/// </summary>
	private readonly RecurringJobSynchronizer synchronizer;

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
	/// <param name="synchronizer">Registers the recurring jobs.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public StartupWorkService(
		IServiceScopeFactory scopeFactory,
		RecurringJobSynchronizer synchronizer,
		ILogger<StartupWorkService> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(synchronizer);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.synchronizer = synchronizer;
		this.logger = logger;
	}
	#endregion

	#region IHostedService Implementation
	/// <inheritdoc />
	/// <exception cref="InvalidOperationException">A step of the start-up work failed.</exception>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		var abandoned = await SendAsync(new AbandonRunningRefreshRunsCommand(), "abandon the runs left running", cancellationToken).ConfigureAwait(false);
		var created = await SendAsync(new EnsureCoverageAreasCommand(PilotCoverageAreas.All), "seed the coverage areas", cancellationToken).ConfigureAwait(false);
		var registered = await synchronizer.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
		LogDone(abandoned, created, registered.Count);
	}

	/// <inheritdoc />
	public Task StopAsync(CancellationToken cancellationToken)
	{
		return Task.CompletedTask;
	}
	#endregion

	#region Private Helpers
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
	/// <param name="recurringJobs">The number of recurring jobs registered.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Start-up work done: {Abandoned} runs abandoned, {Created} areas created, {RecurringJobs} recurring jobs registered")]
	private partial void LogDone(int abandoned, int created, int recurringJobs);
	#endregion
}
