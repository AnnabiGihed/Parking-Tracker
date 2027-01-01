using Android.Content;
using Microsoft.Maui.ApplicationModel;
using ParkingTracker.Application.Features.Shared.Abstractions;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The <see cref="ILinkLauncher"/> of the phone over MAUI <c>Launcher</c>: Waze, Google Maps, store pages, websites and the
///              e-mail application open through Android intents, and an installed application through its launch intent. The manifest
///              declares the <c>https</c>, <c>market</c> and <c>mailto</c> queries and the packages of the payment applications, which
///              Android 11 and later need to see what can answer.
/// </summary>
public sealed class MauiLinkLauncher : ILinkLauncher
{
	#region ILinkLauncher Implementation
	/// <inheritdoc />
	/// <remarks>The cancellation token is not used: starting an intent cannot be cancelled once the call is made.</remarks>
	public Task<bool> OpenAsync(Uri uri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(uri);
		return MainThread.InvokeOnMainThreadAsync(() => Launcher.Default.TryOpenAsync(uri));
	}

	/// <inheritdoc />
	/// <remarks>The cancellation token is not used: starting an intent cannot be cancelled once the call is made.</remarks>
	public Task<bool> OpenAppAsync(string packageName, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(packageName);
		return MainThread.InvokeOnMainThreadAsync(() => TryStartApp(packageName));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts an application with its own launch intent.
	/// </summary>
	/// <param name="packageName">The package name of the application.</param>
	/// <returns><see langword="true"/> when it started; <see langword="false"/> when it is not installed, is disabled or was removed meanwhile.</returns>
	private static bool TryStartApp(string packageName)
	{
		var context = Platform.AppContext;
		if (context.PackageManager?.GetLaunchIntentForPackage(packageName) is not { } intent)
		{
			return false;
		}

		try
		{
			context.StartActivity(intent.AddFlags(ActivityFlags.NewTask));
			return true;
		}
		catch (ActivityNotFoundException)
		{
			return false;
		}
	}
	#endregion
}
