using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using RegionArea = ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas.AreaCode;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What one refresh job does: the area, the job of the area, the sources in the order they are downloaded, and the key
///              of its dead-man check. The region has four plans, the daily one, the roadworks one, the City sectors one and the car models one; a municipality has its daily plan and, for the City of Brussels, the check of its City documents.
/// </summary>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Job">The refresh job of the area.</param>
/// <param name="Sources">The sources, in download order.</param>
/// <param name="DeadManKey">The key of the dead-man check, <c>Region</c>, <c>Roadworks</c>, <c>CitySectors</c>, <c>VehicleModels</c>, <c>CityDocuments</c> or the area code of a municipality.</param>
public sealed record RefreshPlan(string AreaCode, RefreshJob Job, IReadOnlyList<SourceKind> Sources, string DeadManKey)
{
	#region Static Instances
	/// <summary>
	/// The area the region sources are fetched for, the same numbers as the Brussels box of the app.
	/// </summary>
	public static readonly GeoBox RegionEnvelope = new(50.75, 4.23, 50.93, 4.49);

	/// <summary>
	/// The daily refresh of the region: the rules, the car parks, the chargers, the outlines of the municipalities and the mailles.
	/// </summary>
	public static readonly RefreshPlan Region = new(RegionArea.RegionValue, RefreshJob.Daily, [SourceKind.Rules, SourceKind.CarParks, SourceKind.Chargers, SourceKind.AreaOutlines, SourceKind.Mailles], "Region");

	/// <summary>
	/// The hourly refresh of the roadworks and traffic events of the region.
	/// </summary>
	public static readonly RefreshPlan Roadworks = new(RegionArea.RegionValue, RefreshJob.Roadworks, [SourceKind.Works], "Roadworks");

	/// <summary>
	/// The monthly rebuild of the City of Brussels sectors from their documents (ADR-0043); it has no dead-man check of its own.
	/// </summary>
	public static readonly RefreshPlan CitySectors = new(RegionArea.RegionValue, RefreshJob.CitySectors, [SourceKind.CitySectors], nameof(RefreshJob.CitySectors));

	/// <summary>
	/// The monthly rebuild of the car models from the RDW register (ADR-0048); its dead-man check has the key <c>VehicleModels</c>.
	/// </summary>
	public static readonly RefreshPlan VehicleModels = new(RegionArea.RegionValue, RefreshJob.VehicleModels, [SourceKind.VehicleModels], nameof(RefreshJob.VehicleModels));
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the check of the City documents of an area: the one source, with the key <c>CityDocuments</c> for its dead-man check,
	/// which has no address yet.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <returns>The plan.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="areaCode"/> is <see langword="null"/>.</exception>
	public static RefreshPlan CityDocuments(RegionArea areaCode)
	{
		ArgumentNullException.ThrowIfNull(areaCode);
		return new RefreshPlan(areaCode.Value, RefreshJob.CityDocuments, [SourceKind.CityDocuments], nameof(RefreshJob.CityDocuments));
	}

	/// <summary>
	/// Creates the daily refresh of a municipality: the zones, the spaces and the address points, with the area code as the key of
	/// its dead-man check.
	/// </summary>
	/// <param name="areaCode">The code of the municipality.</param>
	/// <returns>The plan.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="areaCode"/> is <see langword="null"/>.</exception>
	public static RefreshPlan Municipality(RegionArea areaCode)
	{
		ArgumentNullException.ThrowIfNull(areaCode);
		return new RefreshPlan(areaCode.Value, RefreshJob.Daily, [SourceKind.Zones, SourceKind.Spaces, SourceKind.AddressPoints], areaCode.Value);
	}
	#endregion
}
