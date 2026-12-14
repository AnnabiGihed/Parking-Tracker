namespace ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Which vehicle a trip is made in, told from where the trip began and where the car is saved (ADR-0046). Android has no
///              bus activity, so the origin against the saved car is the one signal that decides. The values are recorded by name, so
///              a value is only ever appended.
/// </summary>
public enum VehicleKind
{
	/// <summary>
	/// Not known: no saved car, no origin before the in-vehicle transition, or a car saved after the transition. Treated as the car.
	/// </summary>
	Unknown = 0,

	/// <summary>
	/// The trip began at the saved car: the user's own car.
	/// </summary>
	Car = 1,

	/// <summary>
	/// The trip began away from the saved car: a bus, a tram, a taxi or the car of someone else.
	/// </summary>
	Other = 2,
}
