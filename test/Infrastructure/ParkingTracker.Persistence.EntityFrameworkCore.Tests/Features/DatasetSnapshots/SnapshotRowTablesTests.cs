using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Npgsql;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.LowEmissionZones;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AddressPoints;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AreaOutlines;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.CarParks;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ChargingPoints;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.OfficialDocuments;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ParkingRules;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ReservedSpaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.SectorMailles;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.WorkItems;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ZoneSurfaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the ten snapshot row tables on a real PostGIS server (ADR-0025): every table takes a row of its shape,
///              the geometry keeps its EPSG:3857 coordinates, every geometry column has a GiST index, every table has an index that
///              leads with the snapshot, and removing a snapshot removes its rows.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class SnapshotRowTablesTests
{
	#region Constants
	/// <summary>
	/// The spatial reference system of every geometry column.
	/// </summary>
	private const int WebMercator = 3857;
	#endregion

	#region Static Instances
	/// <summary>
	/// Makes the geometries the rows hold.
	/// </summary>
	private static readonly GeometryFactory Factory = new(new PrecisionModel(), WebMercator);

	/// <summary>
	/// The tables that hold a geometry, which each need a GiST index.
	/// </summary>
	private static readonly string[] GeometryTables = ["zone_surfaces", "reserved_spaces", "sector_mailles", "address_points", "works", "car_parks", "charging_points", "area_outlines"];

	/// <summary>
	/// Every snapshot row table.
	/// </summary>
	private static readonly string[] AllTables = [.. GeometryTables, "parking_rules", "official_documents", "reference_municipalities", "reference_city_sectors", "reference_tolerance_sectors", "reference_vehicle_makes", "reference_lez_rules"];
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SnapshotRowTablesTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public SnapshotRowTablesTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Row Tests
	/// <summary>
	/// Verifies that a zone surface keeps its polygon with the spatial reference system and the coordinates it was given.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ZoneSurface_WithAPolygon_ShouldKeepItsGeometry()
	{
		var (connection, snapshotId) = await CreateDatabaseWithSnapshotAsync();
		var polygon = Factory.CreatePolygon([new(485000, 6593000), new(485100, 6593000), new(485100, 6593100), new(485000, 6593000)]);
		using (var write = ParkingDataTestSupport.CreateContext(connection))
		{
			write.Add(new ZoneSurfaceRow
			{
				SnapshotId = snapshotId,
				Ordinal = 0,
				ZoneId = "z1",
				FrenchName = "Zone",
				DutchName = "Zone",
				Municipality = "Bruxelles",
				ColourCode = 3,
				ZoneCode = "A1",
				Shape = Factory.CreateMultiPolygon([polygon]),
			});
			await write.SaveChangesAsync();
		}

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var row = await read.Set<ZoneSurfaceRow>().AsNoTracking().SingleAsync();

		row.Shape.SRID.Should().Be(WebMercator);
		row.Shape.Coordinates.Should().HaveCount(4);
		row.Shape.Coordinates[1].X.Should().Be(485100);
		row.Shape.Coordinates[2].Y.Should().Be(6593100);
		(row.ZoneId, row.ColourCode, row.ZoneCode).Should().Be(("z1", 3, "A1"));
	}

	/// <summary>
	/// Verifies that each of the other nine tables accepts a row of its shape and returns it unchanged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EveryOtherTable_WithARow_ShouldAcceptAndReturnIt()
	{
		var (connection, snapshotId) = await CreateDatabaseWithSnapshotAsync();
		var point = Factory.CreatePoint(new Coordinate(485050, 6593050));
		using (var write = ParkingDataTestSupport.CreateContext(connection))
		{
			write.AddRange(
				new ReservedSpaceRow { SnapshotId = snapshotId, Ordinal = 0, Position = point, ReservationType = 4 },
				new SectorMailleRow { SnapshotId = snapshotId, Ordinal = 0, ZoneCode = "M1", NameFrench = null, Shape = Factory.CreateMultiPolygon() },
				new AddressPointRow { SnapshotId = snapshotId, Ordinal = 0, Text = "12b", HouseNumber = 12, HouseLetter = "b", Position = point },
				new ParkingRuleRow
				{
					SnapshotId = snapshotId,
					Ordinal = 0,
					Code = "A1",
					ZoneType = "Payable",
					PaidDays = [1, 2, 3],
					StartHour = "09:00",
					EndHour = "18:00",
					PaidOnHolidays = true,
					Charge60 = 2.5m,
					MaxTime = 120,
					ActiveFrom = "2026-01-01",
					DisabledOn = null,
				},
				new WorkItemRow
				{
					SnapshotId = snapshotId,
					Ordinal = 0,
					Kind = WorkKind.Event,
					Title = "Market",
					Place = "Place",
					PerformedBy = "City",
					Link = "https://example.test",
					StartsAt = "2026-12-01",
					EndsAt = "2026-12-24",
					Shape = Factory.CreateMultiPoint([point]),
				},
				new CarParkRow { SnapshotId = snapshotId, Ordinal = 0, Address = "Rue 1", Capacity = "250", Position = point },
				new ChargingPointRow { SnapshotId = snapshotId, Ordinal = 0, Operator = "Op", Power = "22 kW", Position = point },
				new OfficialDocumentRow { SnapshotId = snapshotId, Ordinal = 0, Url = "https://example.test/list.pdf", Length = 1024, Sha256 = new string('a', 64) },
				new AreaOutlineRow { SnapshotId = snapshotId, Ordinal = 0, AreaCode = "ixelles", NationalCode = "21009", FrenchName = "Ixelles", DutchName = "Elsene", Shape = Factory.CreateMultiPolygon() });
			await write.SaveChangesAsync();
		}

		using var read = ParkingDataTestSupport.CreateContext(connection);
		(await read.Set<ReservedSpaceRow>().AsNoTracking().SingleAsync()).ReservationType.Should().Be(4);
		(await read.Set<AddressPointRow>().AsNoTracking().SingleAsync()).HouseLetter.Should().Be("b");
		var rule = await read.Set<ParkingRuleRow>().AsNoTracking().SingleAsync();
		rule.PaidDays.Should().Equal(1, 2, 3);
		(rule.Charge60, rule.MaxTime, rule.FreeTime, rule.ActiveFrom, rule.DisabledOn).Should().Be((2.5m, 120, null, "2026-01-01", null));
		var work = await read.Set<WorkItemRow>().AsNoTracking().SingleAsync();
		(work.Kind, work.StartsAt, work.EndsAt).Should().Be((WorkKind.Event, "2026-12-01", "2026-12-24"));
		work.Shape.Should().BeOfType<MultiPoint>().Which.SRID.Should().Be(WebMercator);
		(await read.Set<CarParkRow>().AsNoTracking().SingleAsync()).Position.X.Should().Be(485050);
		(await read.Set<ChargingPointRow>().AsNoTracking().SingleAsync()).Power.Should().Be("22 kW");
		(await read.Set<OfficialDocumentRow>().AsNoTracking().SingleAsync()).Sha256.Should().HaveLength(64);
		var outline = await read.Set<AreaOutlineRow>().AsNoTracking().SingleAsync();
		(outline.AreaCode, outline.NationalCode, outline.DutchName).Should().Be(("ixelles", "21009", "Elsene"));
		(await read.Set<SectorMailleRow>().AsNoTracking().SingleAsync()).NameFrench.Should().BeNull();
	}
	#endregion

	#region Low-Emission Zone Row Tests
	/// <summary>
	/// Verifies that the rules table of the low-emission zone takes a row and returns its days.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LowEmissionRules_WithARow_ShouldAcceptAndReturnIt()
	{
		var (connection, snapshotId) = await CreateDatabaseWithSnapshotAsync();
		using (var write = ParkingDataTestSupport.CreateContext(connection))
		{
			write.Add(new LowEmissionRuleRow { SnapshotId = snapshotId, Ordinal = 0, FuelGroup = "Diesel", Step = "Euro6", Allowed = true, LastAllowedDay = new DateOnly(2027, 12, 31), RulesReadOn = new DateOnly(2026, 12, 28) });
			await write.SaveChangesAsync();
		}

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var row = await read.Set<LowEmissionRuleRow>().AsNoTracking().SingleAsync();

		(row.LastAllowedDay, row.RulesReadOn).Should().Be((new DateOnly(2027, 12, 31), new DateOnly(2026, 12, 28)));
	}
	#endregion

	#region Index Tests
	/// <summary>
	/// Verifies that every geometry column of the snapshot row tables has a GiST index; the indexes of <c>availability_segments</c> and <c>occupied_spaces</c>, which are not snapshot tables, are checked by the migration tests.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GeometryTables_AfterMigration_ShouldHaveAGistIndex()
	{
		var (connection, _) = await CreateDatabaseWithSnapshotAsync();

		var indexed = await QueryAsync(connection, "SELECT tablename FROM pg_indexes WHERE schemaname = 'public' AND tablename NOT IN ('availability_segments', 'occupied_spaces') AND indexdef ILIKE '% USING gist %'");

		indexed.Should().BeEquivalentTo(GeometryTables);
	}

	/// <summary>
	/// Verifies that every table has an index that starts with the snapshot, so the rows of one snapshot are found without a scan.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EveryTable_AfterMigration_ShouldHaveAnIndexLeadingWithTheSnapshot()
	{
		var (connection, _) = await CreateDatabaseWithSnapshotAsync();

		var indexed = await QueryAsync(connection, "SELECT DISTINCT tablename FROM pg_indexes WHERE schemaname = 'public' AND indexdef LIKE '%(\"SnapshotId\"%'");

		indexed.Should().Contain(AllTables);
	}
	#endregion

	#region Cascade Tests
	/// <summary>
	/// Verifies that deleting a snapshot that is not published deletes its rows with it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Snapshot_Deleted_ShouldDeleteItsRows()
	{
		var (connection, snapshotId) = await CreateDatabaseWithSnapshotAsync();
		using (var write = ParkingDataTestSupport.CreateContext(connection))
		{
			write.Add(new CarParkRow { SnapshotId = snapshotId, Ordinal = 0, Address = "Rue 1", Position = Factory.CreatePoint(new Coordinate(1, 1)) });
			await write.SaveChangesAsync();
		}

		using var database = new NpgsqlConnection(connection);
		await database.OpenAsync();
		using var delete = new NpgsqlCommand("DELETE FROM dataset_snapshots", database);
		await delete.ExecuteNonQueryAsync();
		using var count = new NpgsqlCommand("SELECT count(*) FROM car_parks", database);

		(await count.ExecuteScalarAsync()).Should().Be(0L);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a migrated database with one staged snapshot for the rows to belong to.
	/// </summary>
	/// <returns>The connection string and the identifier of the snapshot.</returns>
	private async Task<(string Connection, DatasetSnapshotId SnapshotId)> CreateDatabaseWithSnapshotAsync()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server).ConfigureAwait(false);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1).ConfigureAwait(false);
		return (connection, snapshot.Id);
	}

	/// <summary>
	/// Runs a query that returns one text column.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="sql">The query.</param>
	/// <returns>The values of the column.</returns>
	private static async Task<List<string>> QueryAsync(string connection, string sql)
	{
		using var database = new NpgsqlConnection(connection);
		await database.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(sql, database);
		using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
		var values = new List<string>();
		while (await reader.ReadAsync().ConfigureAwait(false))
		{
			values.Add(reader.GetString(0));
		}

		return values;
	}
	#endregion
}
