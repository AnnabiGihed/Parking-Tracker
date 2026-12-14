namespace ParkingTracker.ViewModels.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The views the Account tab can show: its list and the views that are pushed over it (ui-design.md section 5.5).
/// </summary>
public enum AccountPage
{
	/// <summary>
	/// The list of rows of the account.
	/// </summary>
	Main,

	/// <summary>
	/// The residents' card, pushed over the list.
	/// </summary>
	Card,

	/// <summary>
	/// The vehicle, pushed over the list.
	/// </summary>
	Vehicle,

	/// <summary>
	/// The detection diagnostics, pushed over the list.
	/// </summary>
	Diagnostics,
}
