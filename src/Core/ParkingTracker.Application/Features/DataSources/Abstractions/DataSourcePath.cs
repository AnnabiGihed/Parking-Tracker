namespace ParkingTracker.Application.Features.DataSources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The path one decision reads all its sources from: the live upstream services or the parking data API.
/// </summary>
public enum DataSourcePath
{
	/// <summary>
	/// The live upstream services.
	/// </summary>
	Upstream = 0,

	/// <summary>
	/// The parking data API.
	/// </summary>
	Api = 1,
}
