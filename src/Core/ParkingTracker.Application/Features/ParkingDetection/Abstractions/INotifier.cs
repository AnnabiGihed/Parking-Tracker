namespace ParkingTracker.Application.Features.ParkingDetection.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Port to the notifications of the phone: asks the user for the permission to show them and shows the parking alert.
///              A tap on the alert opens the app. The permission only exists on recent versions of the phone system; on an older
///              one notifications are always allowed. The timer reminders are shown by <see cref="IAlarmScheduler"/>, which works
///              while the app is closed.
/// </summary>
public interface INotifier
{
	#region Methods
	/// <summary>
	/// Tells whether the app may show notifications now.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when notifications are allowed.</returns>
	Task<bool> AreAllowedAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Tells whether the alerts before the paid hours can be shown now: notifications are allowed and the user did not switch off the
	/// category of these alerts.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when the alerts can be shown.</returns>
	Task<bool> ArePaidHoursAlertsAllowedAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Asks the user to allow notifications, unless that is already the case.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when notifications are allowed after the question.</returns>
	Task<bool> RequestPermissionAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Shows one parking alert; a new alert replaces the previous one, so that a wrong alert cannot pile up with the next.
	/// </summary>
	/// <param name="title">The title, for example <c>Paid parking</c> with an icon in front.</param>
	/// <param name="body">The text under the title.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the notification was handed to the system.</returns>
	Task NotifyAsync(string title, string body, CancellationToken cancellationToken = default);

	/// <summary>
	/// Shows the notice that the user drove away from the car: it takes the place of the parking alert of that stop, which is out
	/// of date now, and carries no "Start timer" action, because there is no car left to time.
	/// </summary>
	/// <param name="title">The title.</param>
	/// <param name="body">The text under the title.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the notification was handed to the system.</returns>
	Task NotifyDepartureAsync(string title, string body, CancellationToken cancellationToken = default);
	#endregion
}
