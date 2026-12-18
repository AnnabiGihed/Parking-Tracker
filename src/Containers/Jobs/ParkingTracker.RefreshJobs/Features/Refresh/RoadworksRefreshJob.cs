using Hangfire;
using Hangfire.Server;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "refresh:roadworks": the hourly refresh of the roadworks and traffic events of the region. It
///              retries once, after 5 minutes, and only on a transient failure: a later retry would meet the next hourly run; one run
///              at a time.
/// </summary>
[AutomaticRetry(Attempts = 1, DelaysInSeconds = [300], OnlyOn = [typeof(TransientRefreshFailureException)])]
[DisableConcurrentExecution(60)]
public sealed class RoadworksRefreshJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "refresh:roadworks";
	#endregion

	#region Fields
	/// <summary>
	/// Runs the plan.
	/// </summary>
	private readonly RefreshJobRunner runner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RoadworksRefreshJob"/> class.
	/// </summary>
	/// <param name="runner">Runs the plan.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public RoadworksRefreshJob(RefreshJobRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);
		this.runner = runner;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Refreshes the works of the region.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, which Hangfire fills in.</param>
	/// <param name="cancellationToken">Cancels the run when the host stops.</param>
	/// <returns>A task that completes when the run ended.</returns>
	public Task RunAsync(PerformContext? context, CancellationToken cancellationToken)
	{
		return runner.RunAsync(RefreshPlan.Roadworks, context, cancellationToken);
	}
	#endregion
}
