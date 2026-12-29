namespace ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the app can say about a vehicle and the Brussels low-emission zone today.
/// </summary>
public enum LowEmissionOutcome
{
	/// <summary>
	/// The vehicle may drive in the zone.
	/// </summary>
	Allowed = 1,

	/// <summary>
	/// The vehicle may not drive in the zone, apart from a day pass or an exemption.
	/// </summary>
	NotAllowed = 2,

	/// <summary>
	/// The answer depends on details of the vehicle the app does not ask, such as the exact Euro 6 variant.
	/// </summary>
	Depends = 3,

	/// <summary>
	/// The emission standard is unknown, or the rules are not available.
	/// </summary>
	CannotTell = 4,
}
