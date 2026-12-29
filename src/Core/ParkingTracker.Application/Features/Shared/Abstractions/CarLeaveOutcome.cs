namespace ParkingTracker.Application.Features.Shared.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Says how <see cref="ISettingsStore.LeaveCarAsync"/> ended, so that only a caller that really ended the parking says so.
/// </summary>
public enum CarLeaveOutcome
{
	/// <summary>
	/// The car and its timer are removed.
	/// </summary>
	Removed = 0,

	/// <summary>
	/// The car was no longer saved; somebody else ended the parking.
	/// </summary>
	AlreadyGone = 1,

	/// <summary>
	/// A car parked later is saved; nothing of it was removed.
	/// </summary>
	NewerCar = 2,

	/// <summary>
	/// The car is removed on this phone and the server is still to be told; a car parked later that it holds then stays.
	/// </summary>
	Pending = 3,
}
