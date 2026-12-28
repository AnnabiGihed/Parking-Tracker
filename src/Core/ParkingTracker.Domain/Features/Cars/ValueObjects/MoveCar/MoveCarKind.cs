namespace ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the driver has to do when the paid hours start, which decides the sentence of the "move your car" alert.
/// </summary>
public enum MoveCarKind
{
	/// <summary>
	/// Pay, or move the car.
	/// </summary>
	Pay,

	/// <summary>
	/// Put the parking disc on show (blue zone).
	/// </summary>
	Disc,

	/// <summary>
	/// The app cannot tell whether the card covers the place: check it.
	/// </summary>
	Check,
}
