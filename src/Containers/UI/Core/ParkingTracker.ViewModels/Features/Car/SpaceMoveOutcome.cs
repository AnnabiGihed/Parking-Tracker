namespace ParkingTracker.ViewModels.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Says how moving the saved car to a chosen parking space ended, so that the choice stays open only when trying again can help.
/// </summary>
public enum SpaceMoveOutcome
{
	/// <summary>
	/// The car was saved at the space.
	/// </summary>
	Moved,

	/// <summary>
	/// The car the space was chosen for is no longer the saved one; nothing was written.
	/// </summary>
	CarGone,

	/// <summary>
	/// The store could not be read or refused the write; the same move can be tried again.
	/// </summary>
	NotSaved,
}
