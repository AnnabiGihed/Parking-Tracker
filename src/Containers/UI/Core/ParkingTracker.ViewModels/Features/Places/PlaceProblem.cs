namespace ParkingTracker.ViewModels.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Why the chip of a saved place has no real answer, which tells the Places tab what the chip does when it is tapped.
/// </summary>
public enum PlaceProblem
{
	/// <summary>
	/// The place has a real answer, or is still being read.
	/// </summary>
	None,

	/// <summary>
	/// The place was saved on a building, off the street; the chip opens the picker to move the pin.
	/// </summary>
	OffStreet,

	/// <summary>
	/// The answer could not be confirmed, for example because there is no network; the chip decides the place again.
	/// </summary>
	CantVerify,

	/// <summary>
	/// The check itself failed; the chip decides the place again.
	/// </summary>
	Failed,
}
