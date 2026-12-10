namespace ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What started a refresh run. The numbers are stable.
/// </summary>
public enum RunTrigger
{
	/// <summary>
	/// The recurring job of the area.
	/// </summary>
	Scheduled = 1,

	/// <summary>
	/// An admin asked for the run.
	/// </summary>
	Manual = 2,

	/// <summary>
	/// An automatic retry of a failed or abandoned run for the same scheduled date.
	/// </summary>
	Retry = 3,
}
