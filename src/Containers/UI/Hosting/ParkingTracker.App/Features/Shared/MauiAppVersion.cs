using Microsoft.Maui.ApplicationModel;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IAppVersion"/> over MAUI <see cref="AppInfo"/>: the display version of the build (the Android version name),
///              which CI sets from the release tag.
/// </summary>
public sealed class MauiAppVersion : IAppVersion
{
	#region IAppVersion Implementation
	/// <inheritdoc />
	public Version Current => AppInfo.Current.Version;
	#endregion
}
