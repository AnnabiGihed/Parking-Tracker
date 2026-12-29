using System.Runtime.Versioning;
using Android.App;
using Android.Content;
using AndroidX.Core.App;
using ParkingTracker.App.Resources;
using AndroidColor = Android.Graphics.Color;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Everything the host knows about the notifications of the app in one place: the five channels (the permanent notice of
///              the background service, the parking alerts, the timer reminders, the alerts before the paid hours and the card expiry reminders), the tap that opens the app, and the one way a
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
	/// The id of the channel of the alerts before the paid hours, apart so that it can be silenced without losing the timer.
	/// </summary>
	public const string PaidHoursChannelId = "parking_paid_hours";

	/// <summary>
	/// The id of the channel of the card expiry reminders, apart so that it can be silenced without losing the others.
	/// </summary>
	public const string CardExpiryChannelId = "parking_card_expiry";

	/// <summary>
	/// The id of the permanent notice, the one the plugin of the first version used.
	/// </summary>
	public const int WatchNotificationId = 28351;

	/// <summary>
	/// The one id of the parking alerts: a new alert replaces the previous one instead of stacking (ADR-0033).
	/// </summary>
	public const int AlertId = 4300;

	/// <summary>
	/// The name of the extra of the launch intent that asks the app to open the Car tab with the timer sheet; the tap on "Start timer" sets it.
	/// </summary>
	public const string StartTimerExtra = "startTimer";

	/// <summary>
	/// The name of the extra of the launch intent that asks the app to choose the parking space of the car on the map; the tap on "Choose space" sets it.
	/// </summary>
	public const string ChooseSpaceExtra = "chooseSpace";

	/// <summary>
	/// The request code of the pending intent of the "Start timer" action; the tap on the notification itself uses 0.
	/// </summary>
	private const int StartTimerRequestCode = 1;

	/// <summary>
	/// The request code of the pending intent of the "Choose space" action, apart from the others so that their extras stay apart.
	/// </summary>
	private const int ChooseSpaceRequestCode = 2;

	/// <summary>
	/// The colour of the notifications, the blue of the app.
	/// </summary>
	private const string BrandColour = "#1D4ED8";
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether the user left the category of the alerts before the paid hours on. Before Android 8 there are no categories, and
	/// one that was not created yet cannot be off.
	/// </summary>
	/// <param name="context">The context of the app.</param>
	/// <returns><see langword="false"/> only when the user switched the category off.</returns>
	public static bool IsPaidHoursChannelOn(Context context)
	{
		return !OperatingSystem.IsAndroidVersionAtLeast(26)
			|| context.GetSystemService(Context.NotificationService) is not NotificationManager manager
			|| manager.GetNotificationChannel(PaidHoursChannelId)?.Importance != NotificationImportance.None;
	}

	/// <summary>
	/// Creates the five channels, named in the language in use; creating an existing channel changes nothing but its name, so it is safe
	/// to call each time, and calling it after the language changed renames the channels in place without losing the choices the user
	/// made for them in the settings of the phone.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	public static void EnsureChannels(Context context)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(26) || context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
		{
			return;
		}

		var watch = new NotificationChannel(WatchChannelId, NotificationTexts.WatchChannelName, NotificationImportance.Low);
		watch.EnableLights(false);
		watch.EnableVibration(false);
		watch.SetSound(null, null);
		manager.CreateNotificationChannel(watch);
		manager.CreateNotificationChannel(PrivateChannel(AlertsChannelId, NotificationTexts.AlertsChannelName));
		manager.CreateNotificationChannel(PrivateChannel(TimerChannelId, NotificationTexts.TimerChannelName));
		manager.CreateNotificationChannel(PrivateChannel(PaidHoursChannelId, NotificationTexts.PaidHoursChannelName));
		manager.CreateNotificationChannel(PrivateChannel(CardExpiryChannelId, NotificationTexts.CardExpiryChannelName));
	}

	/// <summary>
	/// Builds the permanent notice of the background service.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <returns>The notification; a tap opens the app and it cannot be swiped away.</returns>
	public static Notification BuildWatchNotice(Context context)
	{
		return Compose(context, WatchChannelId, NotificationTexts.AppTitle, NotificationTexts.WatchText)
			.SetOngoing(true)!
			.SetAutoCancel(false)!
			.SetPriority(NotificationCompat.PriorityLow)!
			.SetOnlyAlertOnce(true)!
			.Build()!;
	}

	/// <summary>
	/// Shows the permanent notice again under its own id, so that it carries the text of the language in use; the system replaces the notice
	/// that is shown without sound or flicker, because it alerts only once.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	public static void RefreshWatchNotice(Context context)
	{
		NotificationManagerCompat.From(context)!.Notify(WatchNotificationId, BuildWatchNotice(context));
	}

	/// <summary>
	/// Shows a notification; a tap opens the app and removes it. On the lock screen only the icon and a hidden-content notice are
	/// shown, because the text of an alert names the zone and the tariff of the place where the car stands.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="id">The id; showing the same id again replaces the notification.</param>
	/// <param name="channelId">The channel: <see cref="AlertsChannelId"/>, <see cref="TimerChannelId"/>, <see cref="PaidHoursChannelId"/> or <see cref="CardExpiryChannelId"/>.</param>
	/// <param name="title">The title.</param>
	/// <param name="body">The text under the title, shown in full.</param>
	public static void Show(Context context, int id, string channelId, string title, string body)
	{
		Post(context, id, ComposeDismissible(context, channelId, title, body));
	}

	/// <summary>
	/// Shows a notification like <see cref="Show"/>, with the actions "Start timer", which opens the app on the Car tab with the
	/// timer sheet open, and "Choose space", which opens the map to choose the parking space of the car.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="id">The id; showing the same id again replaces the notification.</param>
	/// <param name="channelId">The channel: <see cref="AlertsChannelId"/>, <see cref="TimerChannelId"/>, <see cref="PaidHoursChannelId"/> or <see cref="CardExpiryChannelId"/>.</param>
	/// <param name="title">The title.</param>
	/// <param name="body">The text under the title, shown in full.</param>
	public static void ShowWithParkingActions(Context context, int id, string channelId, string title, string body)
	{
		var builder = ComposeDismissible(context, channelId, title, body)
			.AddAction(Resource.Drawable.ic_stat_parking, NotificationTexts.StartTimerLabel, ActionIntent(context, StartTimerExtra, StartTimerRequestCode))!
			.AddAction(Resource.Drawable.ic_stat_parking, NotificationTexts.ChooseSpaceLabel, ActionIntent(context, ChooseSpaceExtra, ChooseSpaceRequestCode))!;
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
	/// Builds the action that brings the app to the front with a request, which the activity reads from the intent.
	/// </summary>
	/// <param name="context">Any context of the app.</param>
	/// <param name="extra">The name of the extra that carries the request.</param>
	/// <param name="requestCode">A request code of its own, so that the pending intent is not the one of the tap on the notification or of another action.</param>
	/// <returns>The pending intent of the launch activity.</returns>
	private static PendingIntent? ActionIntent(Context context, string extra, int requestCode)
	{
		var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty);
		launch?.PutExtra(extra, true);
		return PendingIntent.GetActivity(context, requestCode, launch, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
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
