using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that writes the rows of one snapshot into its row table by bulk copy (ADR-0010), outside the change tracking of
///              the unit of work. Rows are streamed, never held as a whole dataset, and the SHA-256 of their canonical encoding is
///              computed while they are written. A method joins the transaction the caller has open on the server database, so a
///              rollback removes the rows and publication can be atomic with them; without an open transaction the copy commits on
///              its own. The snapshot must exist, and a snapshot is staged once per table: staging it twice fails on the key.
/// </summary>
public interface ISnapshotRowStager
{
	#region Methods
	/// <summary>
	/// Writes the street surfaces of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageZoneSurfacesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ZoneSurface> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the on-street spaces of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageReservedSpacesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ReservedSpace> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the mailles of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageSectorMaillesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SectorMaille> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the address points of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageAddressPointsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<AddressPoint> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the parking rules with their validity texts of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageParkingRulesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ParkingRuleEntry> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the roadworks and events with their validity texts of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageWorksAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<WorkEntry> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the car parks of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageCarParksAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<CarPark> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the charging points of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageChargingPointsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<ChargingPoint> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the fingerprints of the official City documents of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageOfficialDocumentsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SourceFingerprint> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the outlines of the municipalities of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageAreaOutlinesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<AreaOutline> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the municipalities of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageMunicipalitiesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<Municipality> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the sectors of the City of Brussels of a snapshot, each with its streets, its document fingerprints and its tolerance agreements.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageCitySectorsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SectorDefinition> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the sectors that carry tolerance agreements of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageToleranceSectorsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<SectorDefinition> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the curated vehicle makes of a snapshot, each with its aliases.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageVehicleMakesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<VehicleMakeEntry> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the rules of the Brussels low-emission zone of a snapshot.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The number of rows written and their hash.</returns>
	Task<StagedRows> StageLowEmissionZoneRulesAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<LowEmissionRuleEntry> rows, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes the car models of a snapshot, in the order the phone shows them: by make, then the most registered first.
	/// </summary>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="rows">The rows, in the order to keep.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The number of rows written and their hash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshotId"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	Task<StagedRows> StageVehicleModelsAsync(DatasetSnapshotId snapshotId, IAsyncEnumerable<VehicleModelEntry> rows, CancellationToken cancellationToken = default);
	#endregion
}
