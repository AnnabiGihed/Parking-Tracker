namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What made <see cref="ParkingWatcher"/> evaluate the mobility state, reported with each state change.
/// </summary>
public enum MobilityTrigger
{
	/// <summary>
	/// A fix arrived.
	/// </summary>
	Fix = 0,

	/// <summary>
	/// An activity transition arrived.
	/// </summary>
	Transition = 1,

	/// <summary>
	/// A look of the background loop, which also reads the saved car.
	/// </summary>
	Look = 2,

	/// <summary>
	/// The watcher was reset.
	/// </summary>
	Reset = 3,
}
