using Hangfire;
using Hangfire.Server;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

namespace ParkingTracker.RefreshJobs.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "refresh:city-sectors" (ADR-0043 step 11): the monthly rebuild of the City of Brussels sectors from their
///              official documents, which replaces the manual run of the former Python builder (<c>build_city_sectors.py</c>,
///              deleted). It costs ten downloads a month
///              when nothing changed, because a sector whose document is unchanged is published as it was. It retries twice, after 15 and
///              60 minutes, and only on a transient failure; a document the parser cannot read or that lists far fewer streets is not
///              transient, it fails the run until a person looks at it. One run at a time.
/// </summary>
[AutomaticRetry(Attempts = 2, DelaysInSeconds = [900, 3600], OnlyOn = [typeof(TransientRefreshFailureException)])]
[DisableConcurrentExecution(60)]
public sealed class CitySectorsRefreshJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "refresh:city-sectors";
	#endregion

	#region Fields
	/// <summary>
	/// Runs the plan.
	/// </summary>
	private readonly RefreshJobRunner runner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CitySectorsRefreshJob"/> class.
	/// </summary>
	/// <param name="runner">Runs the plan.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public CitySectorsRefreshJob(RefreshJobRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);
		this.runner = runner;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Rebuilds the City sectors.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, which Hangfire fills in.</param>
	/// <param name="cancellationToken">Cancels the run when the host stops.</param>
	/// <returns>A task that completes when the run ended.</returns>
	public Task RunAsync(PerformContext? context, CancellationToken cancellationToken)
	{
		return runner.RunAsync(RefreshPlan.CitySectors, context, cancellationToken);
	}
	#endregion
}
