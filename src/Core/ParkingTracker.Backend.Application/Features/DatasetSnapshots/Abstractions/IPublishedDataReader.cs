using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that reads the rows the server serves (architecture 5.5). Every method reads through no-tracking queries that join
///              the row table to <c>published_datasets</c>, so a staged, rejected or superseded snapshot is never visible, and
///              answers with the rows together with the published datasets they came from and when each was verified. An area
///              with no published dataset for the source answers with no rows and no source, which the caller treats as missing data
///              and not as an empty answer. Methods with a bounding box use the spatial index of the geometry column.
///              Parking rules and official documents have no geometry and ignore the box.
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
	#endregion
}
