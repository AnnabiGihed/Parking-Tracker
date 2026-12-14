namespace ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the phone is doing for the parking detection (T9, ADR-0046): derived by <c>MobilityStateRule</c> from what the
///              detector already knows, never stored by the detector. The values are shown on the diagnostics screen and recorded
///              in its buffer by name, so a value is only ever appended.
/// </summary>
public enum MobilityState
{
	/// <summary>
	/// No evidence since the service started and no car is saved.
	/// </summary>
	Unknown = 0,

	/// <summary>
	/// Not in a motor vehicle and no car is saved: walking, standing or cycling.
	/// </summary>
	Walking = 1,

	/// <summary>
	/// A vehicle trip may be starting: the phone is in a vehicle or a trip attempt is going on, but it is not confirmed.
	/// </summary>
	Starting = 2,

	/// <summary>
	/// In the car of the user: a confirmed trip whose vehicle is the saved car, or whose kind is not known.
	/// </summary>
	Driving = 3,

	/// <summary>
	/// In a vehicle that is not the car of the user, such as a bus or a tram: a confirmed trip that began away from the saved car.
	/// </summary>
	Riding = 4,

	/// <summary>
	/// The car is saved and the user is out of it.
	/// </summary>
	Parked = 5,
}
