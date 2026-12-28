using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that reads the rows the server serves (architecture 5.5). Every method reads through no-tracking queries that join
///              the row table to <c>published_datasets</c>, so a staged, rejected or superseded snapshot is never visible, and
///              answers with the rows together with the published datasets they came from and when each was verified. An area
///              with no published dataset for the source answers with no rows and no source, which the caller treats as missing data
///              and not as an empty answer. Methods with a bounding box use the spatial index of the geometry column.
///              A read with the areas of a query reads only the published datasets of those areas.
///              Parking rules, official documents and the reference data have no geometry and ignore the box.
/// </summary>
public interface IPublishedDataReader
{
	#region Methods
	/// <summary>
	/// Reads the published street surfaces.
	/// </summary>
	/// <param name="query">The area and the box to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<ZoneSurface>> ReadZoneSurfacesAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published on-street spaces.
	/// </summary>
	/// <param name="query">The area and the box to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<ReservedSpace>> ReadReservedSpacesAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published mailles.
	/// </summary>
	/// <param name="query">The area and the box to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<SectorMaille>> ReadSectorMaillesAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published address points.
	/// </summary>
	/// <param name="query">The area and the box to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<AddressPoint>> ReadAddressPointsAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published parking rules with their validity texts.
	/// </summary>
	/// <param name="query">The area to read; the box is ignored.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<ParkingRuleEntry>> ReadParkingRulesAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published roadworks and events with their validity texts.
	/// </summary>
	/// <param name="query">The area and the box to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<WorkEntry>> ReadWorksAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published car parks.
	/// </summary>
	/// <param name="query">The area and the box to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<CarPark>> ReadCarParksAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published charging points.
	/// </summary>
	/// <param name="query">The area and the box to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<ChargingPoint>> ReadChargingPointsAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published fingerprints of the official City documents.
	/// </summary>
	/// <param name="query">The area to read; the box is ignored.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<SourceFingerprint>> ReadOfficialDocumentsAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published municipalities.
	/// </summary>
	/// <param name="query">The area to read; the box is ignored.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<Municipality>> ReadMunicipalitiesAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published sectors of the City of Brussels. A street reads an empty side cell as the whole side; a tolerance
	/// agreement of a sector reads it as not covered.
	/// </summary>
	/// <param name="query">The area to read; the box is ignored.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<SectorDefinition>> ReadCitySectorsAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published sectors that carry tolerance agreements, read as <see cref="ReadCitySectorsAsync"/> reads a sector.
	/// </summary>
	/// <param name="query">The area to read; the box is ignored.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<SectorDefinition>> ReadToleranceSectorsAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published vehicle makes with their aliases, in the order the screens show them.
	/// </summary>
	/// <param name="query">The area to read; the box is ignored.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows and the datasets they came from.</returns>
	Task<PublishedRows<VehicleMakeEntry>> ReadVehicleMakesAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published rules of the Brussels low-emission zone.
	/// </summary>
	/// <param name="query">The area and filters of the read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows of the rules; none while they were never published.</returns>
	Task<PublishedRows<LowEmissionRuleEntry>> ReadLowEmissionZoneRulesAsync(DataQuery query, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the published car models of one make, the most registered first.
	/// </summary>
	/// <param name="query">The area to read; the box is ignored.</param>
	/// <param name="makeCode">The stable code of the make, as published in the vehicle makes.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows of the make (none for a make without models) and the datasets they came from; no source means no models are published yet.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="makeCode"/> is <see langword="null"/>.</exception>
	Task<PublishedRows<VehicleModelEntry>> ReadVehicleModelsAsync(DataQuery query, string makeCode, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the areas whose outline a bounding box touches. The box grows by 50 metres first, so a feature that sits just over the
	/// border of its area, assigned to the area by attribute, still finds its area.
	/// </summary>
	/// <param name="box">The bounding box in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The published outlines dataset, or <see langword="null"/> when none is published (the areas are then empty), and the
	/// codes of the touched areas.</returns>
	Task<TouchedAreas> ReadTouchedAreasAsync(GeoBox box, CancellationToken cancellationToken = default);
	#endregion
}
