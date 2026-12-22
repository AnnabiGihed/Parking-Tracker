using Hangfire;
using Hangfire.Server;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

namespace ParkingTracker.RefreshJobs.Features.VehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "refresh:vehicle-models" (ADR-0048): the monthly rebuild of the car models of the vehicle catalogue
///              from the RDW register, one request of about 25 seconds. It runs once at the first start of a host that has no models
///              yet. It retries twice, after 15 and 60 minutes, and only on a transient failure; an answer the parser refuses or that
///              reached its row limit is not transient, it fails the run until a person looks at it. One run at a time.
/// </summary>
[AutomaticRetry(Attempts = 2, DelaysInSeconds = [900, 3600], OnlyOn = [typeof(TransientRefreshFailureException)])]
[DisableConcurrentExecution(60)]
public sealed class VehicleModelsRefreshJob
{
	#region Constants
	/// <summary>
	/// The identifier of the recurring job.
	/// </summary>
	public const string RecurringJobId = "refresh:vehicle-models";
	#endregion

	#region Fields
	/// <summary>
	/// Runs the plan.
	/// </summary>
	private readonly RefreshJobRunner runner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleModelsRefreshJob"/> class.
	/// </summary>
	/// <param name="runner">Runs the plan.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public VehicleModelsRefreshJob(RefreshJobRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);
		this.runner = runner;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Rebuilds the car models.
	/// </summary>
	/// <param name="context">The context of the Hangfire job, which Hangfire fills in.</param>
	/// <param name="cancellationToken">Cancels the run when the host stops.</param>
	/// <returns>A task that completes when the run ended.</returns>
	public Task RunAsync(PerformContext? context, CancellationToken cancellationToken)
	{
		return runner.RunAsync(RefreshPlan.VehicleModels, context, cancellationToken);
	}
	#endregion
}
