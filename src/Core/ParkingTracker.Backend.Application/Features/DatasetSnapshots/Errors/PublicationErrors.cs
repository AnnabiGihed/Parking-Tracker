using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the refresh pipeline use cases: a busy area, a run that is not running, a retry that is out of date, a
///              job that already runs, and an area or run that does not exist. Codes are stable and dotted.
/// </summary>
public static class PublicationErrors
{
	#region Constants
	/// <summary>
	/// The code of a publication that could not lock its area in time; the failure is transient.
	/// </summary>
	public const string AreaBusyCode = "Refresh.AreaBusy";
	#endregion

	#region Static Instances
	/// <summary>
	/// The area stayed locked by another publication until the lock timeout.
	/// </summary>
	public static readonly Error AreaBusy = new(AreaBusyCode, "Another publication of the area did not finish in time.");

	/// <summary>
	/// The run is not running, so it takes no more steps.
	/// </summary>
	public static readonly Error RunNotRunning = new("RefreshRun.Status.NotRunning", "The run is not running.");

	/// <summary>
	/// A newer run of the job exists, so this one is not retried.
	/// </summary>
	public static readonly Error RetrySuperseded = new("RefreshRun.Retry.Superseded", "A newer run of the job exists; only the latest run is retried.");

	/// <summary>
	/// The job of the area already has a running run.
	/// </summary>
	public static readonly Error AlreadyRunning = new("RefreshRun.AlreadyRunning", "A run of this job is already running.");

	/// <summary>
	/// The run to retry belongs to another area or job.
	/// </summary>
	public static readonly Error RetryMismatch = new("RefreshRun.Retry.Mismatch", "The run to retry belongs to another area or job.");

	/// <summary>
	/// The area does not exist.
	/// </summary>
	public static readonly Error AreaNotFound = new("CoverageArea.NotFound", "The coverage area does not exist.");

	/// <summary>
	/// The run does not exist.
	/// </summary>
	public static readonly Error RunNotFound = new("RefreshRun.NotFound", "The refresh run does not exist.");
	#endregion
}
