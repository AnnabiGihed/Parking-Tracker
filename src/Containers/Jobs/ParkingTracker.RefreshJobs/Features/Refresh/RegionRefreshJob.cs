using Hangfire;
using Hangfire.Server;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "refresh:region": the daily refresh of the rules, the car parks and the chargers of the region. It
///              retries up to three times, after 5, 15 and 60 minutes, and only on a transient failure; one run at a time (a second
///              start waits up to 60 seconds for the lock, then fails).
/// </summary>
[AutomaticRetry(Attempts = 3, DelaysInSeconds = [300, 900, 3600], OnlyOn = [typeof(TransientRefreshFailureException)])]
[DisableConcurrentExecution(60)]
public sealed class RegionRefreshJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "refresh:region";
	#endregion

	#region Fields
	/// <summary>
	/// Runs the plan.
	/// </summary>
	private readonly RefreshJobRunner runner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RegionRefreshJob"/> class.
	/// </summary>
	/// <param name="runner">Runs the plan.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public RegionRefreshJob(RefreshJobRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);
		this.runner = runner;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Refreshes the daily sources of the region.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, which Hangfire fills in.</param>
	/// <param name="cancellationToken">Cancels the run when the host stops.</param>
	/// <returns>A task that completes when the run ended.</returns>
	public Task RunAsync(PerformContext? context, CancellationToken cancellationToken)
	{
		return runner.RunAsync(RefreshPlan.Region, context, cancellationToken);
	}
	#endregion
}
