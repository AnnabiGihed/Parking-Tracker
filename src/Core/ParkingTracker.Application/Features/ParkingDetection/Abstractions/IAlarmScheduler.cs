using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.Application.Features.ParkingDetection.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Port to the alarms of the phone that show reminders while the app is closed: schedules the reminders of a
///              <see cref="ParkingTimer"/>, of the paid hours and of the card expiry as exact alarms when the app is allowed to, as inexact ones
///              otherwise, cancels one group of them, and opens the system screen where the user allows exact alarms.
/// </summary>
public interface IAlarmScheduler
{
	#region Methods
	/// <summary>
	/// Schedules the reminders, replacing the ones scheduled before under the same ids.
	/// </summary>
	/// <param name="reminders">The reminders to show, with their text already written.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with how exactly the reminders will come; <see cref="AlarmPrecision.Exact"/> when there is nothing to schedule.</returns>
	Task<AlarmPrecision> ScheduleAsync(IReadOnlyList<ReminderAlarm> reminders, CancellationToken cancellationToken = default);

	/// <summary>
	/// Cancels the reminders of one group; nothing happens when none is scheduled.
	/// </summary>
	/// <param name="group">The group whose reminders are cancelled.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the alarms are cancelled.</returns>
	Task CancelAsync(ReminderGroup group, CancellationToken cancellationToken = default);

	/// <summary>
	/// Cancels the reminders of one group but one, which is due and may still be on its way.
	/// </summary>
	/// <param name="group">The group whose reminders are cancelled.</param>
	/// <param name="keptId">The id of the reminder that stays scheduled when it is.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the other alarms are cancelled.</returns>
	Task CancelAllButAsync(ReminderGroup group, int keptId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Tells whether the app may schedule exact alarms.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when exact alarms are allowed.</returns>
	Task<bool> CanScheduleExactAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Opens the system screen where the user allows exact alarms for the app. Nothing happens on a system that has none.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the screen was opened.</returns>
	Task OpenExactAlarmSettingsAsync(CancellationToken cancellationToken = default);
	#endregion
}
