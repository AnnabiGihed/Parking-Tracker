using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The <see cref="IActivityRecognitionPermissions"/> of the phone over the MAUI permission
///              <see cref="PhysicalActivityAccess"/>. The system dialog can only be shown from the main thread.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; the developer-PC check covers it (docs/architecture.md, section 6.3).
/// </remarks>
public sealed class MauiActivityRecognitionPermissions : IActivityRecognitionPermissions
{
	#region Constants
	/// <summary>
	/// The preference that remembers that the question was shown, so that it is never shown again by itself.
	/// </summary>
	private const string AskedKey = "activity_permission_asked";
	#endregion

	#region IActivityRecognitionPermissions Implementation
	/// <inheritdoc />
	public async Task<bool> IsGrantedAsync(CancellationToken cancellationToken = default)
	{
		var status = await MainThread.InvokeOnMainThreadAsync(() => Permissions.CheckStatusAsync<PhysicalActivityAccess>()).ConfigureAwait(false);
		return status == PermissionStatus.Granted;
	}

	/// <inheritdoc />
	public Task<bool> WasAskedAsync(CancellationToken cancellationToken = default)
	{
		return Task.FromResult(Preferences.Default.Get(AskedKey, false));
	}

	/// <inheritdoc />
	public async Task<bool> RequestAsync(CancellationToken cancellationToken = default)
	{
		Preferences.Default.Set(AskedKey, true);
		var status = await MainThread.InvokeOnMainThreadAsync(() => Permissions.RequestAsync<PhysicalActivityAccess>()).ConfigureAwait(false);
		return status == PermissionStatus.Granted;
	}
	#endregion
}
