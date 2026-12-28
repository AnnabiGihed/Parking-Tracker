using System.Runtime.Versioning;
using AndroidX.Core.App;
using Microsoft.Maui.ApplicationModel;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The <see cref="INotifier"/> of the phone over <c>NotificationCompat</c> (ADR-0002). Alerts go to their own channel, share one notification id so that a new alert replaces the previous one, and a
///              tap opens the app. They carry the actions "Start timer", which opens the Car tab with the timer sheet, and "Choose space",
///              which opens the choice of the parking space on the map; the notice that the user drove away has no action. Before Android 13 notifications need no question, so asking only reads whether the user switched
///              them off in the settings; from Android 13 the runtime permission is asked in the system dialog, on the main thread.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; the emulator test covers it (docs/architecture.md, section 6.3).
/// </remarks>
public sealed class AndroidNotifier : INotifier
{
	#region INotifier Implementation
	/// <inheritdoc />
	public Task<bool> AreAllowedAsync(CancellationToken cancellationToken = default)
	{
		return Task.FromResult(NotificationManagerCompat.From(Platform.AppContext)!.AreNotificationsEnabled());
	}

	/// <inheritdoc />
	public async Task<bool> ArePaidHoursAlertsAllowedAsync(CancellationToken cancellationToken = default)
	{
		return await AreAllowedAsync(cancellationToken).ConfigureAwait(false) && ParkingNotifications.IsPaidHoursChannelOn(Platform.AppContext);
	}

	/// <inheritdoc />
	public async Task<bool> RequestPermissionAsync(CancellationToken cancellationToken = default)
	{
		if (await AreAllowedAsync(cancellationToken).ConfigureAwait(false))
		{
			return true;
		}

		// Before Android 13 there is nothing to ask: the user switched notifications off in the settings.
		if (!OperatingSystem.IsAndroidVersionAtLeast(33))
		{
			return false;
		}

		var status = await AskPostNotificationsAsync().ConfigureAwait(false);
		return status == PermissionStatus.Granted && await AreAllowedAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task NotifyAsync(string title, string body, CancellationToken cancellationToken = default)
	{
		// One fixed id: a new alert replaces the previous one, so a wrong alert cannot pile up with the next.
		ParkingNotifications.ShowWithParkingActions(Platform.AppContext, ParkingNotifications.AlertId, ParkingNotifications.AlertsChannelId, title, body);
		return Task.CompletedTask;
	}

	/// <inheritdoc />
	public Task NotifyDepartureAsync(string title, string body, CancellationToken cancellationToken = default)
	{
		// The same id as the parking alert: the alert of the place the car left is out of date, so it is replaced.
		ParkingNotifications.Show(Platform.AppContext, ParkingNotifications.AlertId, ParkingNotifications.AlertsChannelId, title, body);
		return Task.CompletedTask;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Shows the system question for the notification permission, which exists from Android 13; the system dialog needs the main thread.
	/// </summary>
	/// <returns>A task with the answer of the user.</returns>
	[SupportedOSPlatform("android33.0")]
	private static Task<PermissionStatus> AskPostNotificationsAsync()
	{
		return MainThread.InvokeOnMainThreadAsync(() => Permissions.RequestAsync<Permissions.PostNotifications>());
	}
	#endregion
}
