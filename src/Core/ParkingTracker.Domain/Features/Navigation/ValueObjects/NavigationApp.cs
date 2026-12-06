namespace ParkingTracker.Domain.Features.Navigation.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The application the user chose to drive to a free spot with, which the "Go there" button of the nearest-spot card opens.
/// </summary>
public enum NavigationApp
{
	/// <summary>
	/// Waze (the default).
	/// </summary>
	Waze,

	/// <summary>
	/// Google Maps with driving directions.
	/// </summary>
	GoogleMaps,
}
