namespace ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Where a refresh run is: running, then succeeded, failed or abandoned. A run finishes once. The numbers are stable.
/// </summary>
public enum RunStatus
{
	/// <summary>
	/// The run started and has not finished.
	/// </summary>
	Running = 1,

	/// <summary>
	/// Every required source was published or verified unchanged.
	/// </summary>
	Succeeded = 2,

	/// <summary>
	/// A required source failed or was rejected, or the job failed.
	/// </summary>
	Failed = 3,

	/// <summary>
	/// The host stopped during the run; found at the next start.
	/// </summary>
	Abandoned = 4,
}
