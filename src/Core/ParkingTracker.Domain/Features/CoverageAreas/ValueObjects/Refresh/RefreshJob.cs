using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The recurring jobs that refresh a coverage area, each with its own schedule and its own set of sources. The
///              numbers are stable.
/// </summary>
public enum RefreshJob
{
	/// <summary>
	/// The daily refresh: the municipality layers of a municipality, or the rules, car parks and chargers of the region.
	/// </summary>
	Daily = 1,

	/// <summary>
	/// The hourly refresh of the roadworks and traffic events of the region.
	/// </summary>
	Roadworks = 2,

	/// <summary>
	/// The monthly check of the City of Brussels sector documents (ADR-0052).
	/// </summary>
	CityDocuments = 3,

	/// <summary>
	/// The rebuild of the City of Brussels sectors from the official sector documents, a region reference dataset (ADR-0043).
	/// </summary>
	CitySectors = 4,

	/// <summary>
	/// The monthly rebuild of the car models of the vehicle catalogue from the RDW register, a region reference dataset (ADR-0048).
	/// </summary>
	VehicleModels = 5,
}
