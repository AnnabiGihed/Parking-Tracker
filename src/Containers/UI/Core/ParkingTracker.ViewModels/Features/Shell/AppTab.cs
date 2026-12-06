namespace ParkingTracker.ViewModels.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The four tabs of the shell (ui-design.md section 2), in the order the tab bar shows them.
/// </summary>
public enum AppTab
{
	/// <summary>
	/// The map with the verdict banner, the search and the sheet.
	/// </summary>
	Here,

	/// <summary>
	/// The parked car, the timer and the parking alerts.
	/// </summary>
	Car,

	/// <summary>
	/// Home, Work and the favourite places.
	/// </summary>
	Places,

	/// <summary>
	/// The account, the residents' card, the vehicle, the appearance and the privacy notice.
	/// </summary>
	Account,
}
