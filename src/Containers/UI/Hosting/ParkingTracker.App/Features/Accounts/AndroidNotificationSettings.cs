using Android.Content;
using Android.Provider;
using Microsoft.Maui.ApplicationModel;
using ParkingTracker.ViewModels.Features.Account;
using AndroidUri = Android.Net.Uri;

namespace ParkingTracker.App.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="INotificationSettings"/> of the phone: opens the notification settings of this app (the channels, among
///              them the parking alerts) with the system intent <c>ACTION_APP_NOTIFICATION_SETTINGS</c> from Android 8. The oldest
///              phones the app supports (Android 7) have no such screen, so they get the details page of the app, which holds the
///              notifications switch. The intent starts a new task, because it is started from the application context.
/// </summary>
public sealed class AndroidNotificationSettings : INotificationSettings
{
	#region INotificationSettings Implementation
	/// <inheritdoc />
	public void Open()
	{
		var context = Platform.AppContext;
		var intent = OperatingSystem.IsAndroidVersionAtLeast(26)
			? new Intent(Settings.ActionAppNotificationSettings).PutExtra(Settings.ExtraAppPackage, context.PackageName)
			: new Intent(Settings.ActionApplicationDetailsSettings, AndroidUri.Parse("package:" + context.PackageName));
		intent.AddFlags(ActivityFlags.NewTask);
		context.StartActivity(intent);
	}
	#endregion
}
