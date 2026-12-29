namespace ParkingTracker.Application.Features.Shared.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What became of a change of the parked car or its timer, for callers that must tell the driver when it was lost.
/// </summary>
public enum CarSaveOutcome
{
	/// <summary>
	/// The change is made; it is written, or waits to be written.
	/// </summary>
	Saved = 0,

	/// <summary>
	/// The car of the account changed because of sharing (ADR-0058) before the change reached the server: it is not saved anywhere.
	/// </summary>
	DroppedBySharing = 1,
}
