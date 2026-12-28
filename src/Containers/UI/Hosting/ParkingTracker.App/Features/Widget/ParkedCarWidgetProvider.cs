using Android.App;
using Android.Appwidget;
using Android.Content;

namespace ParkingTracker.App.Features.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The home screen widget of the parked car (ADR-0057). The system calls it when a widget is placed, every 30 minutes and
///              after the last one is removed. It is exported, as a widget provider that the system calls; another app that sends it a
///              broadcast can only make it draw what is true. It holds no logic of its own.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; what the widget says is decided and tested in the Application layer.
/// </remarks>
[BroadcastReceiver(Name = "be.parkingtracker.app.ParkedCarWidgetProvider", Label = "@string/parked_car_widget_label", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData("android.appwidget.provider", Resource = "@xml/parked_car_widget_info")]
public sealed class ParkedCarWidgetProvider : AppWidgetProvider
{
	#region Overrides
	/// <inheritdoc />
	public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds) => CarWidgetRedraw.Run(this);

	/// <inheritdoc />
	public override void OnDisabled(Context? context)
	{
		if (context is not null)
		{
			AndroidParkedCarWidget.CancelRedraw(context);
		}
	}
	#endregion
}
