using System.Runtime.Versioning;
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using AndroidColor = Android.Graphics.Color;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Everything the host knows about the notifications of the app in one place: the three channels (the permanent notice of
///              the background service, the parking alerts and the timer reminders), the tap that opens the app, and the one way a
///              notification is built and shown. The ids and texts of the permanent notice are those of the background-location
///              plugin of the first version, so an update replaces its notice instead of adding a second one.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; the emulator test covers it (docs/architecture.md, section 6.3).
/// </remarks>
internal static class ParkingNotifications
{
	#region Constants
	/// <summary>
	/// The id of the channel of the permanent notice, the one the plugin of the first version used.
	/// </summary>
	public const string WatchChannelId = "com.equimaps.capacitor_background_geolocation";

	/// <summary>
	/// The id of the channel of the parking alerts.
	/// </summary>
	public const string AlertsChannelId = "parking_alerts";

	/// <summary>
	/// The id of the channel of the timer reminders.
	/// </summary>
	public const string TimerChannelId = "parking_timer";

	/// <summary>
	/// The id of the permanent notice, the one the plugin of the first version used.
	/// </summary>
	public const int WatchNotificationId = 28351;

	/// <summary>
	/// The one id of the parking alerts: a new alert replaces the previous one instead of stacking (ADR-0033).
	/// </summary>
	public const int AlertId = 4300;

	/// <summary>
	/// The title of the permanent notice and of the app in the timer reminders.
	/// </summary>
	public const string AppTitle = "Parking Tracker";

	/// <summary>
	/// The title of the timer reminders: a parking sign and the name of the app.
	/// </summary>
	public const string TimerTitle = "\U0001F17F️ Parking Tracker";

	/// <summary>
	/// The text of the permanent notice.
	/// </summary>
	public const string WatchText = "Watching where you park, to tell you if it is free or paid.";

	/// <summary>
	/// The name of the extra of the launch intent that asks the app to open the Car tab with the timer sheet; the tap on "Start timer" sets it.
	/// </summary>
	public const string StartTimerExtra = "startTimer";

	/// <summary>
	/// The label of the one action of a parking alert.
	/// </summary>
	public const string StartTimerLabel = "Start timer";

	/// <summary>
	/// The request code of the pending intent of the "Start timer" action; the tap on the notification itself uses 0.
	/// </summary>
	private const int StartTimerRequestCode = 1;

	/// <summary>
	/// The colour of the notifications, the blue of the app.
	/// </summary>
	private const string BrandColour = "#1D4ED8";
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates the three channels; creating an existing channel changes nothing, so it is safe to call each time.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	public static void EnsureChannels(Context context)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(26) || context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
		{
			return;
		}

		var watch = new NotificationChannel(WatchChannelId, "Parking check in the background", NotificationImportance.Low);
		watch.EnableLights(false);
		watch.EnableVibration(false);
		watch.SetSound(null, null);
		manager.CreateNotificationChannel(watch);
		manager.CreateNotificationChannel(PrivateChannel(AlertsChannelId, "Parking alerts"));
		manager.CreateNotificationChannel(PrivateChannel(TimerChannelId, "Parking timer"));
	}

	/// <summary>
	/// Builds the permanent notice of the background service.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <returns>The notification; a tap opens the app and it cannot be swiped away.</returns>
	public static Notification BuildWatchNotice(Context context)
	{
		return Compose(context, WatchChannelId, AppTitle, WatchText)
			.SetOngoing(true)!
			.SetAutoCancel(false)!
			.SetPriority(NotificationCompat.PriorityLow)!
			.SetOnlyAlertOnce(true)!
			.Build()!;
	}

	/// <summary>
	/// Shows a notification; a tap opens the app and removes it. On the lock screen only the icon and a hidden-content notice are
	/// shown, because the text of an alert names the zone and the tariff of the place where the car stands.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="id">The id; showing the same id again replaces the notification.</param>
	/// <param name="channelId">The channel: <see cref="AlertsChannelId"/> or <see cref="TimerChannelId"/>.</param>
	/// <param name="title">The title.</param>
	/// <param name="body">The text under the title, shown in full.</param>
	public static void Show(Context context, int id, string channelId, string title, string body)
	{
		Post(context, id, ComposeDismissible(context, channelId, title, body));
	}

	/// <summary>
	/// Shows a notification like <see cref="Show"/>, with the action "Start timer", which opens the app on the Car tab with the
	/// timer sheet open.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="id">The id; showing the same id again replaces the notification.</param>
	/// <param name="channelId">The channel: <see cref="AlertsChannelId"/> or <see cref="TimerChannelId"/>.</param>
	/// <param name="title">The title.</param>
	/// <param name="body">The text under the title, shown in full.</param>
	public static void ShowWithStartTimer(Context context, int id, string channelId, string title, string body)
	{
		var builder = ComposeDismissible(context, channelId, title, body)
			.AddAction(Resource.Drawable.ic_stat_parking, StartTimerLabel, StartTimerIntent(context))!;
		Post(context, id, builder);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a notification with what every one of the app shares: the icon, colour, texts and tap action. The caller adds what
	/// makes the kind different (permanent or dismissible, priority, lock-screen visibility) and builds it.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="channelId">The channel.</param>
	/// <param name="title">The title.</param>
	/// <param name="body">The text under the title, shown in full when the notification is expanded.</param>
	/// <returns>The builder, ready for the settings of the kind.</returns>
	private static NotificationCompat.Builder Compose(Context context, string channelId, string title, string body)
	{
		return new NotificationCompat.Builder(context, channelId)
			.SetContentTitle(title)!
			.SetContentText(body)!
			.SetStyle(new NotificationCompat.BigTextStyle().BigText(body))!
			.SetSmallIcon(Resource.Drawable.ic_stat_parking)!
			.SetColor(AndroidColor.ParseColor(BrandColour))!
			.SetContentIntent(OpenAppIntent(context))!;
	}

	/// <summary>
	/// Starts a dismissible, high-priority notification whose content is hidden on the lock screen.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="channelId">The channel.</param>
	/// <param name="title">The title.</param>
	/// <param name="body">The text under the title.</param>
	/// <returns>The builder, ready for an action or for <see cref="Post"/>.</returns>
	private static NotificationCompat.Builder ComposeDismissible(Context context, string channelId, string title, string body)
	{
		EnsureChannels(context);
		return Compose(context, channelId, title, body)
			.SetOngoing(false)!
			.SetAutoCancel(true)!
			.SetPriority(NotificationCompat.PriorityHigh)!
			.SetVisibility(NotificationCompat.VisibilityPrivate)!;
	}

	/// <summary>
	/// Builds the notification and hands it to the system.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="id">The id; the same id replaces the notification.</param>
	/// <param name="builder">The notification to show.</param>
	private static void Post(Context context, int id, NotificationCompat.Builder builder)
	{
		NotificationManagerCompat.From(context)!.Notify(id, builder.Build()!);
	}

	/// <summary>
	/// Makes a channel of important notifications whose content is hidden on the lock screen.
	/// </summary>
	/// <param name="id">The id of the channel.</param>
	/// <param name="name">The name the user sees in the settings.</param>
	/// <returns>The channel.</returns>
	[SupportedOSPlatform("android26.0")]
	private static NotificationChannel PrivateChannel(string id, string name)
	{
		return new NotificationChannel(id, name, NotificationImportance.High) { LockscreenVisibility = NotificationVisibility.Private };
	}

	/// <summary>
	/// Builds the action that brings the app to the front with the request to open the timer, which the activity reads from the intent.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <returns>The pending intent of the launch activity, with its own request code so that it is not the one of the tap on the notification.</returns>
	private static PendingIntent? StartTimerIntent(Context context)
	{
		var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty);
		launch?.PutExtra(StartTimerExtra, true);
		return PendingIntent.GetActivity(context, StartTimerRequestCode, launch, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
	}

	/// <summary>
	/// Builds the tap action that brings the app to the front, or starts it.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <returns>The pending intent of the launch activity.</returns>
	private static PendingIntent? OpenAppIntent(Context context)
	{
		var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty);
		return PendingIntent.GetActivity(context, 0, launch, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
	}
	#endregion
}
