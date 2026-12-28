namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What applies where the car stands, taken from the verdict of the spot decision (ADR-0057).
/// </summary>
public enum CarWidgetStatus
{
	/// <summary>
	/// Free: covered by the card or a free zone.
	/// </summary>
	Free,

	/// <summary>
	/// Paid parking applies, but not at this moment.
	/// </summary>
	FreeNow,

	/// <summary>
	/// The driver has to pay.
	/// </summary>
	Pay,

	/// <summary>
	/// A parking disc is needed.
	/// </summary>
	ParkingDisc,

	/// <summary>
	/// The driver has to check the card.
	/// </summary>
	CheckCard,

	/// <summary>
	/// The driver has to check the signs, also for a place with a time limit.
	/// </summary>
	CheckSigns,

	/// <summary>
	/// The driver has to check the house number.
	/// </summary>
	CheckNumber,

	/// <summary>
	/// The space is reserved.
	/// </summary>
	Reserved,

	/// <summary>
	/// The car is in a car park, about which the app says nothing.
	/// </summary>
	CarPark,
}
