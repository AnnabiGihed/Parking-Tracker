using Android.App;
using System.Globalization;
using Android.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.App.Resources;
using ParkingTracker.App.Features.Widget;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Receives the alarm of a reminder (timer, before the paid hours, or card expiry) and shows its notification, so that the reminder
///              comes while the app is closed (ADR-0002); the group of the reminder picks the channel and the title. After an alert
///              before the paid hours it refreshes the plan, which extends the days ahead (ADR-0056). It is not exported: only the
///              alarm manager, through the pending intent of <see cref="AndroidAlarmScheduler"/>, can call it. It holds no logic besides reading the intent.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; the emulator test covers it (docs/architecture.md, section 6.3).
/// </remarks>
[BroadcastReceiver(Name = "be.parkingtracker.app.TimerAlarmReceiver", Enabled = true, Exported = false)]
public sealed partial class TimerAlarmReceiver : BroadcastReceiver
{
	#region Constants
	/// <summary>
	/// The name of the extra that carries the id of the reminder.
	/// </summary>
	public const string IdExtra = "reminderId";

	/// <summary>
	/// The name of the extra that carries the text of the reminder.
	/// </summary>
	public const string BodyExtra = "reminderBody";

	/// <summary>
	/// The name of the extra that carries the <see cref="ReminderGroup"/> of the reminder as a number.
	/// </summary>
	public const string GroupExtra = "reminderGroup";
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override void OnReceive(Context? context, Intent? intent)
	{
		if (context is null || intent is null)
		{
			return;
		}

		var id = intent.GetIntExtra(IdExtra, ParkingTimer.EndId);

		// An alarm set by an earlier version carries no group, and only the timer had alarms then.
		var group = (ReminderGroup)intent.GetIntExtra(GroupExtra, (int)ReminderGroup.Timer);
		var body = intent.GetStringExtra(BodyExtra);
		switch (group)
		{
			case ReminderGroup.PaidHours:
				ShowPaidHours(context, id, body);
				break;
			case ReminderGroup.CardExpiry:
				var expiry = CardExpiryTextFormatter.Title(id, CultureInfo.CurrentUICulture);
				ParkingNotifications.Show(context, id, ParkingNotifications.CardExpiryChannelId, expiry, body ?? expiry);
				break;
			default:
				ParkingNotifications.Show(context, id, ParkingNotifications.TimerChannelId, NotificationTexts.TimerTitle, body ?? TimerTextFormatter.Body(ReminderKind.End, 0, string.Empty, CultureInfo.CurrentUICulture));

				// The time line of the widget changes when the timer ends.
				CarWidgetRedraw.Run(this);
				break;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Shows an alert before the paid hours and plans the alerts again.
	/// </summary>
	/// <param name="context">The context of the broadcast.</param>
	/// <param name="id">The id of the reminder.</param>
	/// <param name="body">The text of the alert, or <see langword="null"/> when the alarm carried none.</param>
	private void ShowPaidHours(Context context, int id, string? body)
	{
		var title = MoveCarTextFormatter.Title(CultureInfo.CurrentUICulture);
		ParkingNotifications.Show(context, id, ParkingNotifications.PaidHoursChannelId, title, body ?? title);
		if (IPlatformApplication.Current?.Services is { } services)
		{
			// The work is asynchronous, so the system is asked to keep the process until it has finished.
			var pending = GoAsync();
			_ = RefreshAsync(services, pending);
		}
	}

	/// <summary>
	/// Plans the alerts before the paid hours again. A failure is logged; the broadcast is always finished.
	/// </summary>
	/// <param name="services">The root provider of the app.</param>
	/// <param name="pending">The handle that keeps the process alive; finished at the end.</param>
	/// <returns>A task that completes when the work ended.</returns>
	private static async Task RefreshAsync(IServiceProvider services, PendingResult? pending)
	{
		try
		{
			await BroadcastWork.WaitWithinLimitAsync(services.GetRequiredService<IMoveCarAlertPlanner>().RefreshAsync()).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogRefreshFailed(services.GetRequiredService<ILogger<TimerAlarmReceiver>>(), exception);
		}
		finally
		{
			pending?.Finish();
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that planning the alerts again failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Refreshing the alerts before the paid hours failed")]
	private static partial void LogRefreshFailed(ILogger logger, Exception exception);
	#endregion
}
