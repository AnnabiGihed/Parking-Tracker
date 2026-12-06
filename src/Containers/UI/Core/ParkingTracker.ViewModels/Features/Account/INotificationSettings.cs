namespace ParkingTracker.ViewModels.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the notification settings of the phone for this app (ui-design.md section 5.5): the "Notifications" row of the
///              Account tab opens them, because the user switches the parking alerts channel on or off there and the app cannot do it
///              itself. The host implements it; the web page cannot open a screen of the phone.
/// </summary>
public interface INotificationSettings
{
	#region Methods
	/// <summary>
	/// Opens the notification settings of this app.
	/// </summary>
	void Open();
	#endregion
}
