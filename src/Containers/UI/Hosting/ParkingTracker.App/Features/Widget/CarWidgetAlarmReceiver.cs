using Android.App;
using Android.Content;

namespace ParkingTracker.App.Features.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Receives the alarm of the next moment the widget's answer changes and draws it again; it shows no notification. It is not
///              exported: only the alarm manager, through the pending intent of <see cref="AndroidParkedCarWidget"/>, can call it.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; what the widget says is decided and tested in the Application layer.
/// </remarks>
[BroadcastReceiver(Name = "be.parkingtracker.app.CarWidgetAlarmReceiver", Exported = false)]
public sealed class CarWidgetAlarmReceiver : BroadcastReceiver
{
	#region Constants
	/// <summary>
	/// The action of the alarm.
	/// </summary>
	public const string RedrawAction = "be.parkingtracker.app.REDRAW_CAR_WIDGET";
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override void OnReceive(Context? context, Intent? intent)
	{
		if (string.Equals(intent?.Action, RedrawAction, StringComparison.Ordinal))
		{
			CarWidgetRedraw.Run(this);
		}
	}
	#endregion
}
