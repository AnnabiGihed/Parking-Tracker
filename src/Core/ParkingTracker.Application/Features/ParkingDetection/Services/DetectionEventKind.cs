namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The kinds of event that <see cref="DetectionDiagnostics"/> keeps for the diagnostics screen. The screen turns each kind
///              into a translated line; the application layer exposes codes only (ADR-0044). A kind is only ever appended.
/// </summary>
public enum DetectionEventKind
{
	/// <summary>
	/// The mobility state changed: the subject is the new state and the detail the old one.
	/// </summary>
	StateChanged = 0,

	/// <summary>
	/// An activity transition arrived: the subject is the activity and the detail is <c>Entered</c> or <c>Left</c>.
	/// </summary>
	ActivityTransition = 1,

	/// <summary>
	/// The background service changed its tracking mode: the subject is the new mode.
	/// </summary>
	ModeChanged = 2,

	/// <summary>
	/// The detector confirmed a trip.
	/// </summary>
	TripConfirmed = 3,

	/// <summary>
	/// The vehicle of the trip was told from the saved car: the subject is the kind and the metres are the distance from the origin to the car.
	/// </summary>
	VehicleKindDecided = 4,

	/// <summary>
	/// A parking was found and handed to the command.
	/// </summary>
	ParkingFound = 5,

	/// <summary>
	/// A stop at the end of a ride in a vehicle that is not the car was found, and nothing was saved.
	/// </summary>
	RideEnded = 6,

	/// <summary>
	/// The question whether the user drove away was not asked, because the trip began away from the saved car.
	/// </summary>
	DepartureSuppressed = 7,

	/// <summary>
	/// The question whether the user drove away was answered: the subject is the outcome.
	/// </summary>
	DepartureAnswered = 8,
}
