using Hangfire;
using Hangfire.Server;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring job "refresh:&lt;area&gt;", for example "refresh:bruxelles": the daily refresh of the zones, the spaces and
///              the address points of one municipality, each read from its layer with a filter on the server. It retries up to three
///              times, after 5, 15 and 60 minutes, and only on a transient failure; one run at a time (a second start waits up to 60
///              seconds for the lock, then fails).
/// </summary>
[AutomaticRetry(Attempts = 3, DelaysInSeconds = [300, 900, 3600], OnlyOn = [typeof(TransientRefreshFailureException)])]
[DisableConcurrentExecution(60)]
public sealed class MunicipalityRefreshJob
{
	#region Fields
	/// <summary>
	/// Runs the plan.
	/// </summary>
	private readonly RefreshJobRunner runner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MunicipalityRefreshJob"/> class.
	/// </summary>
	/// <param name="runner">Runs the plan.</param>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> is <see langword="null"/>.</exception>
	public MunicipalityRefreshJob(RefreshJobRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);
		this.runner = runner;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets the identifier of the recurring job of a municipality.
	/// </summary>
	/// <param name="areaCode">The code of the municipality.</param>
	/// <returns>The identifier, <c>refresh:</c> followed by the code.</returns>
	public static string RecurringJobIdOf(string areaCode)
	{
		return $"refresh:{areaCode}";
	}

	/// <summary>
	/// Refreshes the daily sources of a municipality.
	/// </summary>
	/// <param name="areaCode">The code of the municipality, for example <c>bruxelles</c>.</param>
	/// <param name="context">The context of the Hangfire job, which Hangfire fills in.</param>
	/// <param name="cancellationToken">Cancels the run when the host stops.</param>
	/// <returns>A task that completes when the run ended.</returns>
	/// <exception cref="ArgumentException">The code is not a valid area code.</exception>
	public Task RunAsync(string areaCode, PerformContext? context, CancellationToken cancellationToken)
	{
		var code = AreaCode.Create(areaCode);
		if (code.IsFailure)
		{
			throw new ArgumentException("The area code is not valid.", nameof(areaCode));
		}

		return runner.RunAsync(RefreshPlan.Municipality(code.Value), context, cancellationToken);
	}
	#endregion
}
