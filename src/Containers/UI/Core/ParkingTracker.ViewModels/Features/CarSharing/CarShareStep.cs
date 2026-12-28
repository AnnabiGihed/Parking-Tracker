namespace ParkingTracker.ViewModels.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The sheet of the shared car that is open.
/// </summary>
public enum CarShareStep
{
	/// <summary>
	/// No sheet.
	/// </summary>
	None = 0,

	/// <summary>
	/// The code of another person is typed.
	/// </summary>
	EnterCode = 1,

	/// <summary>
	/// What joining means is shown, to be confirmed.
	/// </summary>
	ConfirmJoin = 2,

	/// <summary>
	/// The own saved car has to be cleared first, to be confirmed.
	/// </summary>
	ConfirmClearCar = 3,

	/// <summary>
	/// What stopping means is shown, to be confirmed.
	/// </summary>
	ConfirmStop = 4,
}
