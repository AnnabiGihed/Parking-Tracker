namespace ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The three ways planning the "move your car" alerts from a spot answer can end. "Nothing to warn about" and "cannot
///              tell" are kept apart, because only the first may remove alerts that are already planned.
/// </summary>
public enum MoveCarPlanOutcome
{
	/// <summary>
	/// The paid hours start again and the driver has to be warned.
	/// </summary>
	Planned,

	/// <summary>
	/// The answer needs no alert: the card covers the place, nobody may park there, the stay is limited, or no paid hours come.
	/// </summary>
	NotNeeded,

	/// <summary>
	/// The rules could not be checked.
	/// </summary>
	Unknown,
}
