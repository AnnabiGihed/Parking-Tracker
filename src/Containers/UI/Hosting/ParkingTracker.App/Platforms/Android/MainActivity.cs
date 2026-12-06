using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.App.Features.ParkingDetection;
using ParkingTracker.App.Features.Shared;

// The namespace is the root one, not one per folder: a namespace ParkingTracker.App.Platforms.Android would hide Android.* inside the host.
namespace ParkingTracker.App;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The launcher activity. Its Java name is fixed to <c>be.parkingtracker.app.MainActivity</c>, as in the first version of
///              the app; otherwise .NET generates a <c>crc64…</c> name, shortcuts to the old component break and the emulator test's
///              <c>am start</c> fails. The screen survives rotation and similar changes without restarting the activity. It reads the
///              intent that started or reached it: the "Start timer" action of a parking alert is passed on to the screen through
///              <see cref="LaunchRequests"/>. It holds no other logic, so it is covered by the emulator and not by unit tests.
/// </summary>
[Activity(Name = "be.parkingtracker.app.MainActivity", Theme = "@style/Maui.MainTheme.NoActionBar", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask, ConfigurationChanges = HandledChanges)]
public class MainActivity : MauiAppCompatActivity
{
	#region Constants
	/// <summary>
	/// The configuration changes the activity handles itself, so rotation or a keyboard does not restart the web view.
	/// </summary>
	private const ConfigChanges HandledChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
		| ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.KeyboardHidden
		| ConfigChanges.Keyboard | ConfigChanges.Navigation;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);

		// A restored activity (after process death) gets the original intent back; its extra was already served, so it is not read again.
		if (savedInstanceState is null)
		{
			PassOnRequest(Intent);
		}
	}

	/// <inheritdoc />
	protected override void OnNewIntent(Intent? intent)
	{
		base.OnNewIntent(intent);
		PassOnRequest(intent);
		if (intent is not null)
		{
			Intent = intent;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Records the request of the "Start timer" action when the intent carries it, and removes it so that a rotation or a later start does not repeat it.
	/// The caller keeps the cleaned intent as the current one, so a restore does not replay the extra.
	/// </summary>
	/// <param name="intent">The intent that started or reached the activity.</param>
	private static void PassOnRequest(Intent? intent)
	{
		if (intent is null || !intent.GetBooleanExtra(ParkingNotifications.StartTimerExtra, false))
		{
			return;
		}

		intent.RemoveExtra(ParkingNotifications.StartTimerExtra);
		IPlatformApplication.Current?.Services.GetService<LaunchRequests>()?.RequestTimer();
	}
	#endregion
}
