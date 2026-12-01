using Microsoft.Maui.ApplicationModel;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The "Physical activity" permission as a MAUI permission, which MAUI Essentials does not have (ADR-0033). It is a runtime
///              permission from Android 10 (API 29); before that Google Play services read the activity with an install-time
///              permission, so nothing is asked and MAUI reports it as granted.
/// </summary>
public sealed class PhysicalActivityAccess : Permissions.BasePlatformPermission
{
	#region Properties
	/// <inheritdoc />
	public override (string androidPermission, bool isRuntime)[] RequiredPermissions
	{
		get
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			{
				return [];
			}

			return [(Android.Manifest.Permission.ActivityRecognition, true)];
		}
	}
	#endregion
}
