namespace ParkingTracker.Domain.Features.Cars.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Says whether the car stands on the street or in a car park (ADR-0055), and whether the app only thinks so or the
///              driver said so. The names are stored with the parked car, so a value is only ever added, never renamed.
/// </summary>
public enum ParkingPlaceKind
{
	/// <summary>
	/// The car stands on the street, as far as the app knows; the rules of the street apply.
	/// </summary>
	Street = 0,

	/// <summary>
	/// The app thinks that the car stands in a car park; the rules of the street are still shown, because the app may be wrong.
	/// </summary>
	CarParkGuessed = 1,

	/// <summary>
	/// The driver said that the car stands in a car park; the rules of the street do not apply.
	/// </summary>
	CarParkConfirmed = 2,
}
