using Android.App;
using System.Globalization;
using Android.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.App.Resources;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Receives the alarm of a reminder (timer, before the paid hours, or card expiry) and shows its notification, so that the reminder
///              comes while the app is closed (ADR-0002); the group of the reminder picks the channel and the title. A reminder of the
///              timer or before the paid hours is shown only when <see cref="ReminderAlarmGuard"/> says it still concerns the saved
///              car. After an alert before the paid hours it refreshes the plan, which extends the days ahead (ADR-0056). It is not
///              exported: only the alarm manager, through the pending intent of <see cref="AndroidAlarmScheduler"/>, can call it. It
///              holds no logic besides reading the intent.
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

	/// <summary>
	/// The name of the extra that carries when the car of the reminder was parked, in milliseconds since 1970.
	/// </summary>
	public const string CarParkedAtExtra = "reminderCarParkedAt";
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
		if (group == ReminderGroup.CardExpiry)
		{
			var expiry = CardExpiryTextFormatter.Title(id, CultureInfo.CurrentUICulture);
			ParkingNotifications.Show(context, id, ParkingNotifications.CardExpiryChannelId, expiry, body ?? expiry);
			return;
		}

		if (IPlatformApplication.Current?.Services is not { } services)
		{
			Show(context, group, id, body);
			return;
		}

		// An alarm set by an earlier version carries no car, and its reminder is shown.
		DateTimeOffset? parkedAt = intent.HasExtra(CarParkedAtExtra) ? DateTimeOffset.FromUnixTimeMilliseconds(intent.GetLongExtra(CarParkedAtExtra, 0)) : null;

		// The work is asynchronous, so the system is asked to keep the process until it has finished.
		var pending = GoAsync();
		_ = FinishAfterAsync(ShowIfStillParkedAsync(services, context, group, id, body, parkedAt), pending);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Shows the notification of a reminder about the parked car.
	/// </summary>
	/// <param name="context">The context of the broadcast.</param>
	/// <param name="group">The group of the reminder: the timer or the paid hours.</param>
	/// <param name="id">The id of the reminder.</param>
	/// <param name="body">The text of the reminder, or <see langword="null"/> when the alarm carried none.</param>
	private static void Show(Context context, ReminderGroup group, int id, string? body)
	{
		if (group == ReminderGroup.PaidHours)
		{
			var title = MoveCarTextFormatter.Title(CultureInfo.CurrentUICulture);
			ParkingNotifications.Show(context, id, ParkingNotifications.PaidHoursChannelId, title, body ?? title);
			return;
		}

		ParkingNotifications.Show(context, id, ParkingNotifications.TimerChannelId, NotificationTexts.TimerTitle, body ?? TimerTextFormatter.Body(ReminderKind.End, 0, string.Empty, CultureInfo.CurrentUICulture));
	}

	/// <summary>
	/// Shows the reminder unless its car is gone, then plans the alerts before the paid hours again, or draws the widget again,
	/// whose time line changes when the timer ends. A failure is logged.
	/// </summary>
	/// <param name="services">The root provider of the app.</param>
	/// <param name="context">The context of the broadcast.</param>
	/// <param name="group">The group of the reminder.</param>
	/// <param name="id">The id of the reminder.</param>
	/// <param name="body">The text of the reminder, or <see langword="null"/>.</param>
	/// <param name="parkedAt">When the car of the reminder was parked, or <see langword="null"/>.</param>
	/// <returns>A task that completes when the work ended.</returns>
	private static async Task ShowIfStillParkedAsync(IServiceProvider services, Context context, ReminderGroup group, int id, string? body, DateTimeOffset? parkedAt)
	{
		try
		{
			if (await services.GetRequiredService<ReminderAlarmGuard>().ShouldShowAsync(parkedAt, group).ConfigureAwait(false))
			{
				Show(context, group, id, body);
			}

			await (group == ReminderGroup.PaidHours
				? services.GetRequiredService<IMoveCarAlertPlanner>().RefreshAsync()
				: services.GetRequiredService<ICarWidgetUpdater>().RefreshAsync()).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogReminderFailed(services.GetRequiredService<ILogger<TimerAlarmReceiver>>(), exception);
		}
	}

	/// <summary>
	/// Finishes the broadcast when the work ended or the limit of a broadcast passed.
	/// </summary>
	/// <param name="work">The work, which reports its own failures.</param>
	/// <param name="pending">The handle that keeps the process alive.</param>
	/// <returns>A task that completes when the broadcast is finished.</returns>
	private static async Task FinishAfterAsync(Task work, PendingResult? pending)
	{
		await BroadcastWork.WaitWithinLimitAsync(work).ConfigureAwait(false);
		pending?.Finish();
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that showing a reminder, or the work after it, failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Showing a parking reminder, or refreshing after it, failed")]
	private static partial void LogReminderFailed(ILogger logger, Exception exception);
	#endregion
}
