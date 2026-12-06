namespace ParkingTracker.Application.Features.ClientConfig.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the version of the running app (the display version of the build), which the minimum version of the server is
///              compared with.
/// </summary>
public interface IAppVersion
{
	#region Properties
	/// <summary>
	/// Gets the version of the running app.
	/// </summary>
	Version Current { get; }
	#endregion
}
