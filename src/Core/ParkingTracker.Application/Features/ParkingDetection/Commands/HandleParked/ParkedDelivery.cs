namespace ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Says how the user was told about a parked car, so that the caller can finish the job when the notification was not
///              the way.
/// </summary>
public enum ParkedDelivery
{
	/// <summary>
	/// A notification was sent; the app was not in front of the user.
	/// </summary>
	Notified = 0,

	/// <summary>
	/// No notification was sent, because the app is on screen; the screen shows a message and checks the place itself.
	/// </summary>
	OnScreen = 1,

	/// <summary>
	/// The other phone of a shared car had saved this stop: nothing is saved or told here.
	/// </summary>
	SavedByOther = 2,

	/// <summary>
	/// Nothing was saved.
	/// </summary>
	NotSaved = 3,
}
