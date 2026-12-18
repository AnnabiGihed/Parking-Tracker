using Hangfire;
using Hangfire.Server;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "check:city-documents": the check of the official documents of the City of Brussels, every six hours
///              by default. It retries twice, after 5 and 15 minutes, and only on a transient failure: the data is stale after seven
///              hours, so a later retry would meet the next run; one run at a time.
/// </summary>
[AutomaticRetry(Attempts = 2, DelaysInSeconds = [300, 900], OnlyOn = [typeof(TransientRefreshFailureException)])]
[DisableConcurrentExecution(60)]
public sealed class CityDocumentsCheckJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "check:city-documents";

	/// <summary>
	/// The code of the area the check serves.
	/// </summary>
	public const string Area = "bruxelles";
	#endregion

	#region Fields
	/// <summary>
	/// Runs the plan.
	/// </summary>
	private readonly RefreshJobRunner runner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentsCheckJob"/> class.
	/// </summary>
	/// <param name="runner">Runs the plan.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public CityDocumentsCheckJob(RefreshJobRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);
		this.runner = runner;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Checks the City documents.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, which Hangfire fills in.</param>
	/// <param name="cancellationToken">Cancels the run when the host stops.</param>
	/// <returns>A task that completes when the run ended.</returns>
	public Task RunAsync(PerformContext? context, CancellationToken cancellationToken)
	{
		return runner.RunAsync(RefreshPlan.CityDocuments(AreaCode.Create(Area).Value), context, cancellationToken);
	}
	#endregion
}
