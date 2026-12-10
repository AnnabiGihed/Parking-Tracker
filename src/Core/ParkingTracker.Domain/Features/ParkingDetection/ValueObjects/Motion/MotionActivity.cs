namespace ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The kinds of physical activity the phone's activity recognition reports and the parking detection cares about.
///              Walking on foot is <see cref="Walking"/> or <see cref="Running"/>: the platform has no single "on foot" transition.
/// </summary>
public enum MotionActivity
{
	/// <summary>
	/// The phone is in a road vehicle.
	/// </summary>
	InVehicle,

	/// <summary>
	/// The phone is on a bicycle, which is never a car trip.
	/// </summary>
	OnBicycle,

	/// <summary>
	/// The user walks.
	/// </summary>
	Walking,

	/// <summary>
	/// The user runs.
	/// </summary>
	Running,

	/// <summary>
	/// The phone does not move.
	/// </summary>
	Still,
}
