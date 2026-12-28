using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Views;
using Android.Widget;
using ParkingTracker.Application.Features.Cars.Abstractions;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using AndroidApplication = Android.App.Application;

namespace ParkingTracker.App.Features.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IParkedCarWidget"/> of the phone (ADR-0057): draws every placed widget with <see cref="RemoteViews"/> and sets
///              one inexact alarm, which wakes nothing, for the next moment the answer changes. It writes nothing to storage and logs
///              nothing; Android itself keeps the last drawn text for the home screen.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; what the widget says is decided and tested in the Application layer.
/// </remarks>
public sealed class AndroidParkedCarWidget : IParkedCarWidget
{
	#region Constants
	/// <summary>
	/// The request code of the alarm and of the tap, away from the ids of the notifications and their alarms.
	/// </summary>
	public const int RequestCode = 4310;
	#endregion

	#region IParkedCarWidget Implementation
	/// <inheritdoc />
	public bool IsPlaced => PlacedIds(AndroidApplication.Context).Length > 0;

	/// <inheritdoc />
	public void Show(CarWidgetText text, DateTimeOffset? nextChange)
	{
		ArgumentNullException.ThrowIfNull(text);
		var context = AndroidApplication.Context;
		var ids = PlacedIds(context);
		if (ids.Length == 0)
		{
			return;
		}

		var views = new RemoteViews(context.PackageName, Resource.Layout.parked_car_widget);
		SetLine(views, Resource.Id.parked_car_widget_street, text.Street);
		SetLine(views, Resource.Id.parked_car_widget_status, text.Status);
		SetLine(views, Resource.Id.parked_car_widget_time, text.Time);
		views.SetContentDescription(Resource.Id.parked_car_widget_root, text.Description);
		views.SetOnClickPendingIntent(Resource.Id.parked_car_widget_root, OpenCarTab(context));
		AppWidgetManager.GetInstance(context)!.UpdateAppWidget(ids, views);
		ScheduleRedraw(context, nextChange);
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Drops the alarm of the next drawing, when the last widget was removed.
	/// </summary>
	/// <param name="context">The context.</param>
	public static void CancelRedraw(Context context) => ScheduleRedraw(context, null);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gets the ids of the placed widgets.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <returns>The ids; empty when none is placed or the phone has no widgets.</returns>
	private static int[] PlacedIds(Context context)
	{
		var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(ParkedCarWidgetProvider)));
		return AppWidgetManager.GetInstance(context)?.GetAppWidgetIds(component) ?? [];
	}

	/// <summary>
	/// Writes a line, and hides it when it is empty.
	/// </summary>
	/// <param name="views">The widget.</param>
	/// <param name="id">The id of the line.</param>
	/// <param name="value">The words.</param>
	private static void SetLine(RemoteViews views, int id, string value)
	{
		views.SetTextViewText(id, value);
		views.SetViewVisibility(id, value.Length == 0 ? ViewStates.Gone : ViewStates.Visible);
	}

	/// <summary>
	/// Builds the tap on the widget, which opens the Car tab.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <returns>The immutable pending intent.</returns>
	private static PendingIntent OpenCarTab(Context context)
	{
		var intent = new Intent(context, Java.Lang.Class.FromType(typeof(MainActivity)));
		intent.SetAction(MainActivity.OpenCarExtra);
		intent.PutExtra(MainActivity.OpenCarExtra, true);
		intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
		return PendingIntent.GetActivity(context, RequestCode, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
	}

	/// <summary>
	/// Sets or drops the alarm of the next drawing. The alarm is inexact and does not wake the phone: nobody looks at a home
	/// screen while the phone sleeps.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="at">The moment, or <see langword="null"/> to drop the alarm.</param>
	private static void ScheduleRedraw(Context context, DateTimeOffset? at)
	{
		if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarms)
		{
			return;
		}

		var intent = new Intent(context, Java.Lang.Class.FromType(typeof(CarWidgetAlarmReceiver)));
		intent.SetAction(CarWidgetAlarmReceiver.RedrawAction);
		var pending = PendingIntent.GetBroadcast(context, RequestCode, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
		if (at is { } moment)
		{
			alarms.Set(AlarmType.Rtc, moment.ToUnixTimeMilliseconds(), pending);
		}
		else
		{
			alarms.Cancel(pending);
		}
	}
	#endregion
}
