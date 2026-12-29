using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.HouseNumbers;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AddressPoints;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AreaOutlines;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.CarParks;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ChargingPoints;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.CitySectors;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Municipalities;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.OfficialDocuments;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ParkingRules;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ReservedSpaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.SectorMailles;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ToleranceSectors;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.LowEmissionZones;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleMakes;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleModels;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.WorkItems;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ZoneSurfaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the rows the server serves, through no-tracking queries on the server context (architecture 5.5); the zone surfaces
///              carry the key of their availability segment. A row is
///              visible only when a <c>published_datasets</c> row points to its snapshot for the source in question. The read has
///              two steps that agree by construction: the first statement joins the published datasets to their snapshots, ordered
///              by area code, and gives the snapshots and the moment each was verified; the second statement selects the rows of
///              exactly those snapshot identifiers. A publication between the two statements cannot mix snapshots, because the rows
///              are never chosen by the pointer again; the result is the view of the first statement, and a snapshot is not deleted
///              while it is published. Staged, rejected and superseded snapshots are never pointed to. A bounding box becomes a
///              rectangle in EPSG:3857 and an <c>ST_Intersects</c> filter that the GiST index of the geometry column serves. The areas a
///              box touches are the ones whose published outline intersects the box grown by 50 metres; a read of a query that lists
///              areas only joins the datasets of those areas.
/// </summary>
internal sealed class PublishedDataReader : IPublishedDataReader
{
	#region Constants
	/// <summary>
	/// How far a box grows before it is checked against the outlines, in metres: a feature assigned to an area by attribute can sit
	/// just over its border.
	/// </summary>
	private const double TouchBufferMetres = 50;
	#endregion

	#region Fields
	/// <summary>
	/// The server database context; its queries are never tracked.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedDataReader"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public PublishedDataReader(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IPublishedDataReader Implementation
	/// <inheritdoc />
	public async Task<PublishedRows<ZoneSurface>> ReadZoneSurfacesAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		var rows = await ReadAsync<ZoneSurfaceRow, ZoneSurfaceRow>(SourceKind.Zones, query, rectangle => row => row.Shape.Intersects(rectangle), row => row, cancellationToken).ConfigureAwait(false);
		var surfaces = await new ZoneSegmentResolver(dbContext).ResolveAsync(rows.Rows, rows.Sources, query.Box, cancellationToken).ConfigureAwait(false);
		return new PublishedRows<ZoneSurface>(surfaces, rows.Sources, rows.Exceeded);
	}

	/// <inheritdoc />
	public Task<PublishedRows<ReservedSpace>> ReadReservedSpacesAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<ReservedSpaceRow, ReservedSpace>(
			SourceKind.Spaces,
			query,
			rectangle => row => row.Position.Intersects(rectangle),
			row => new ReservedSpace(SnapshotGeometry.ToGeoPoint(row.Position), row.ReservationType),
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<SectorMaille>> ReadSectorMaillesAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<SectorMailleRow, SectorMaille>(
			SourceKind.Mailles,
			query,
			rectangle => row => row.Shape.Intersects(rectangle),
			row => new SectorMaille(row.ZoneCode, row.NameFrench, SnapshotGeometry.ToShape(row.Shape)),
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<AddressPoint>> ReadAddressPointsAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<AddressPointRow, AddressPoint>(
			SourceKind.AddressPoints,
			query,
			rectangle => row => row.Position.Intersects(rectangle),
			row => new AddressPoint(row.Text, new HouseNumber(row.HouseNumber, row.HouseLetter), SnapshotGeometry.ToMercatorPoint(row.Position)),
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<ParkingRuleEntry>> ReadParkingRulesAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<ParkingRuleRow, ParkingRuleEntry>(SourceKind.Rules, query, null, ToEntry, cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<WorkEntry>> ReadWorksAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<WorkItemRow, WorkEntry>(SourceKind.Works, query, rectangle => row => row.Shape.Intersects(rectangle), ToEntry, cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<CarPark>> ReadCarParksAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<CarParkRow, CarPark>(
			SourceKind.CarParks,
			query,
			rectangle => row => row.Position.Intersects(rectangle),
			row => new CarPark(SnapshotGeometry.ToGeoPoint(row.Position), row.Name, row.Address, row.Capacity, row.DisabledCapacity, row.Operator, row.Phone, row.MaxHeight),
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<ChargingPoint>> ReadChargingPointsAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<ChargingPointRow, ChargingPoint>(
			SourceKind.Chargers,
			query,
			rectangle => row => row.Position.Intersects(rectangle),
			row => new ChargingPoint(SnapshotGeometry.ToGeoPoint(row.Position), row.Operator, row.Points, row.Power, row.Standard, row.Type),
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<SourceFingerprint>> ReadOfficialDocumentsAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<OfficialDocumentRow, SourceFingerprint>(
			SourceKind.CityDocuments,
			query,
			null,
			row => new SourceFingerprint(row.Url, row.ETag, row.Length, row.LastModified, row.Sha256),
			cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<Municipality>> ReadMunicipalitiesAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<MunicipalityRow, Municipality>(SourceKind.Municipalities, query, null, ReferenceRowJson.ToMunicipality, cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<SectorDefinition>> ReadCitySectorsAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<CitySectorRow, SectorDefinition>(SourceKind.CitySectors, query, null, ReferenceRowJson.ToSector, cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<SectorDefinition>> ReadToleranceSectorsAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<ToleranceSectorRow, SectorDefinition>(SourceKind.ToleranceSectors, query, null, ReferenceRowJson.ToSector, cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<VehicleMakeEntry>> ReadVehicleMakesAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<VehicleMakeRow, VehicleMakeEntry>(SourceKind.VehicleMakes, query, null, ReferenceRowJson.ToVehicleMake, cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<LowEmissionRuleEntry>> ReadLowEmissionZoneRulesAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		return ReadAsync<LowEmissionRuleRow, LowEmissionRuleEntry>(SourceKind.LowEmissionZoneRules, query, null, ReferenceRowJson.ToLowEmissionRule, cancellationToken);
	}

	/// <inheritdoc />
	public Task<PublishedRows<VehicleModelEntry>> ReadVehicleModelsAsync(DataQuery query, string makeCode, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(makeCode);
		return ReadAsync<VehicleModelRow, VehicleModelEntry>(
			SourceKind.VehicleModels,
			query,
			null,
			row => row.MakeCode == makeCode,
			ReferenceRowJson.ToVehicleModel,
			cancellationToken);
	}

	/// <inheritdoc />
	public async Task<TouchedAreas> ReadTouchedAreasAsync(GeoBox box, CancellationToken cancellationToken = default)
	{
		var found = await (
			from dataset in dbContext.Set<PublishedDataset>().AsNoTracking()
			join snapshot in dbContext.Set<DatasetSnapshot>().AsNoTracking() on dataset.SnapshotId equals snapshot.Id
			where dataset.Source == SourceKind.AreaOutlines
			select new { snapshot.AreaCode, SnapshotId = snapshot.Id, dataset.VerifiedAtUtc })
			.FirstOrDefaultAsync(cancellationToken)
			.ConfigureAwait(false);
		if (found is null)
		{
			return new TouchedAreas(null, []);
		}

		var snapshotId = found.SnapshotId;
		var rectangle = SnapshotGeometry.ToRectangle(box, TouchBufferMetres);
		var codes = await dbContext.Set<AreaOutlineRow>().AsNoTracking()
			.Where(row => row.SnapshotId == snapshotId && row.Shape.Intersects(rectangle))
			.Select(row => row.AreaCode)
			.Distinct()
			.OrderBy(code => code)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return new TouchedAreas(
			new PublishedSource(found.AreaCode, snapshotId, found.VerifiedAtUtc),
			[.. codes.Select(code => AreaCode.Create(code).Value)]);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the published rows of one source and the datasets they came from.
	/// </summary>
	/// <typeparam name="TRow">The row type of the table.</typeparam>
	/// <typeparam name="TResult">The type the rows are turned into.</typeparam>
	/// <param name="source">The source whose published datasets are read.</param>
	/// <param name="query">The area, the box and the row limit to read; one row more than the limit is read to tell that it was exceeded.</param>
	/// <param name="spatialFilter">Makes the filter of rows that intersect a rectangle, or <see langword="null"/> for a table without geometry.</param>
	/// <param name="toResult">Turns a stored row into its result.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows (at most the limit) with <see cref="PublishedRows{TRow}.Exceeded"/> set when there were more, and the datasets.</returns>
	private Task<PublishedRows<TResult>> ReadAsync<TRow, TResult>(
		SourceKind source,
		DataQuery query,
		Func<Geometry, Expression<Func<TRow, bool>>>? spatialFilter,
		Func<TRow, TResult> toResult,
		CancellationToken cancellationToken)
		where TRow : SnapshotRow
	{
		return ReadAsync(source, query, spatialFilter, null, toResult, cancellationToken);
	}

	/// <summary>
	/// Reads the published rows of one source that pass a filter of their own, and the datasets they came from.
	/// </summary>
	/// <typeparam name="TRow">The row type of the table.</typeparam>
	/// <typeparam name="TResult">The type the rows are turned into.</typeparam>
	/// <param name="source">The source whose published datasets are read.</param>
	/// <param name="query">The area, the box and the row limit to read; one row more than the limit is read to tell that it was exceeded.</param>
	/// <param name="spatialFilter">Makes the filter of rows that intersect a rectangle, or <see langword="null"/> for a table without geometry.</param>
	/// <param name="rowFilter">Keeps the rows that pass, or <see langword="null"/> to keep every row; it runs in the database.</param>
	/// <param name="toResult">Turns a stored row into its result.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The rows (at most the limit) with <see cref="PublishedRows{TRow}.Exceeded"/> set when there were more, and the datasets.</returns>
	private async Task<PublishedRows<TResult>> ReadAsync<TRow, TResult>(
		SourceKind source,
		DataQuery query,
		Func<Geometry, Expression<Func<TRow, bool>>>? spatialFilter,
		Expression<Func<TRow, bool>>? rowFilter,
		Func<TRow, TResult> toResult,
		CancellationToken cancellationToken)
		where TRow : SnapshotRow
	{
		ArgumentNullException.ThrowIfNull(query);
		var datasets = dbContext.Set<PublishedDataset>().AsNoTracking().Where(dataset => dataset.Source == source);
		var snapshots = dbContext.Set<DatasetSnapshot>().AsNoTracking();
		var area = query.Area;
		if (area is not null)
		{
			snapshots = snapshots.Where(snapshot => snapshot.AreaCode == area);
		}

		var areas = query.Areas;
		if (areas is not null)
		{
			snapshots = snapshots.Where(snapshot => areas.Contains(snapshot.AreaCode));
		}

		var sources = await (
			from dataset in datasets
			join snapshot in snapshots on dataset.SnapshotId equals snapshot.Id
			orderby snapshot.AreaCode
			select new { snapshot.AreaCode, SnapshotId = snapshot.Id, dataset.VerifiedAtUtc })
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		var snapshotIds = sources.Select(found => found.SnapshotId).ToList();
		var rows = dbContext.Set<TRow>().AsNoTracking().Where(row => snapshotIds.Contains(row.SnapshotId));
		if (rowFilter is not null)
		{
			rows = rows.Where(rowFilter);
		}

		if (query.Box is { } box && spatialFilter is not null)
		{
			rows = rows.Where(spatialFilter(SnapshotGeometry.ToRectangle(box)));
		}

		var ordered = rows.OrderBy(row => row.SnapshotId).ThenBy(row => row.Ordinal);
		var limit = query.RowLimit;
		var stored = await (limit is { } cap ? ordered.Take(cap + 1) : ordered).ToListAsync(cancellationToken).ConfigureAwait(false);
		var exceeded = limit is { } maximum && stored.Count > maximum;
		return new PublishedRows<TResult>(
			[.. stored.Take(limit ?? stored.Count).Select(toResult)],
			[.. sources.Select(found => new PublishedSource(found.AreaCode, found.SnapshotId, found.VerifiedAtUtc))],
			exceeded);
	}

	/// <summary>
	/// Turns a stored parking rule into its entry.
	/// </summary>
	/// <param name="row">The stored row.</param>
	/// <returns>The rule with its validity texts.</returns>
	private static ParkingRuleEntry ToEntry(ParkingRuleRow row)
	{
		var type = Enum.TryParse<ZoneType>(row.ZoneType, out var parsed) ? parsed : (ZoneType?)null;
		var days = row.PaidDays.Select(day => (DayOfWeek)day).ToHashSet();
		var rule = new ParkingRule(type, row.Name, days, row.StartHour, row.EndHour, row.PaidOnHolidays, row.Charge60, row.FreeTime, row.MaxTime, row.Fee);
		return new ParkingRuleEntry(row.Code, rule, row.ActiveFrom, row.DisabledOn);
	}

	/// <summary>
	/// Turns a stored roadwork or event into its entry.
	/// </summary>
	/// <param name="row">The stored row.</param>
	/// <returns>The work with its validity texts.</returns>
	private static WorkEntry ToEntry(WorkItemRow row)
	{
		var (points, surface) = SnapshotGeometry.ToWorkShape(row.Shape);
		return new WorkEntry(new WorkItem(row.Kind, points, surface, row.Title, row.Place, row.ToText, row.FromText, row.PerformedBy, row.Link), row.StartsAt, row.EndsAt);
	}
	#endregion
}
