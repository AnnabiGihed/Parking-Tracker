namespace ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Says what <see cref="HandleDroveAwayCommand"/> did: nothing because the user is still at the car or no car is
///              saved, or it ended the parked state and told the user by a notification or leaves the telling to the screen.
/// </summary>
public enum DroveAwayOutcome
{
	/// <summary>
	/// No car is saved or the user has not left it; nothing changed. Also returned when the car was already gone or a car parked
	/// later is saved.
	/// </summary>
	StillParked = 0,

	/// <summary>
	/// The parked state ended and a notification said so; the app was not in front of the user.
	/// </summary>
	Notified = 1,

	/// <summary>
	/// The parked state ended and no notification was sent, because the app is on screen; the screen shows a message instead.
	/// </summary>
	OnScreen = 2,

	/// <summary>
	/// The car was cleared and nothing is said: the car is shared and the server has not confirmed it yet.
	/// </summary>
	Cleared = 3,
}
