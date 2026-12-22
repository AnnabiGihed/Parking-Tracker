using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AreaOutlines;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="SnapshotRowStager"/> on a real PostGIS server (ADR-0025): every row table takes its rows by
///              binary copy and gives them back unchanged through the published reader, the content hash is the same for the same
///              rows and another for a changed or reordered row, and a copy on a caller's transaction leaves nothing behind when
///              the transaction is rolled back.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class SnapshotRowStagerTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SnapshotRowStagerTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public SnapshotRowStagerTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that zone surfaces are copied and read back, with the null identifier kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ZoneSurfaces_Staged_ShouldRoundTrip()
	{
		ZoneSurface[] rows = [ParkingDataRows.Zone("z1", ParkingDataRows.Inside), ParkingDataRows.Zone(null, ParkingDataRows.Outside)];

		var read = await RoundTripAsync(SourceKind.Zones, rows, (stager, id, stream) => stager.StageZoneSurfacesAsync(id, stream), reader => reader.ReadZoneSurfacesAsync(new DataQuery()), "zone_surfaces");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
	}

	/// <summary>
	/// Verifies that reserved spaces are copied and read back to the precision of the projection.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReservedSpaces_Staged_ShouldRoundTrip()
	{
		ReservedSpace[] rows = [ParkingDataRows.Space(ParkingDataRows.Inside, 4), ParkingDataRows.Space(ParkingDataRows.Outside, 7)];

		var read = await RoundTripAsync(SourceKind.Spaces, rows, (stager, id, stream) => stager.StageReservedSpacesAsync(id, stream), reader => reader.ReadReservedSpacesAsync(new DataQuery()), "reserved_spaces");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering().Using<double>(context => context.Subject.Should().BeApproximately(context.Expectation, 1e-7)).WhenTypeIs<double>());
	}

	/// <summary>
	/// Verifies that mailles are copied and read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SectorMailles_Staged_ShouldRoundTrip()
	{
		SectorMaille[] rows = [ParkingDataRows.Maille("M1", ParkingDataRows.Inside), ParkingDataRows.Maille("M2", ParkingDataRows.Outside)];

		var read = await RoundTripAsync(SourceKind.Mailles, rows, (stager, id, stream) => stager.StageSectorMaillesAsync(id, stream), reader => reader.ReadSectorMaillesAsync(new DataQuery()), "sector_mailles");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
	}

	/// <summary>
	/// Verifies that address points are copied and read back with their house number.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddressPoints_Staged_ShouldRoundTrip()
	{
		AddressPoint[] rows = [ParkingDataRows.Address("12A", ParkingDataRows.Inside), ParkingDataRows.Address("7", ParkingDataRows.Outside)];

		var read = await RoundTripAsync(SourceKind.AddressPoints, rows, (stager, id, stream) => stager.StageAddressPointsAsync(id, stream), reader => reader.ReadAddressPointsAsync(new DataQuery()), "address_points");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
	}

	/// <summary>
	/// Verifies that parking rules are copied and read back with their days and validity texts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkingRules_Staged_ShouldRoundTrip()
	{
		ParkingRuleEntry[] rows = [ParkingDataRows.Rule("A1"), ParkingDataRows.Rule("B2")];

		var read = await RoundTripAsync(SourceKind.Rules, rows, (stager, id, stream) => stager.StageParkingRulesAsync(id, stream), reader => reader.ReadParkingRulesAsync(new DataQuery()), "parking_rules");

		read.Select(entry => entry.Code).Should().Equal("A1", "B2");
		read.Should().BeEquivalentTo(rows);
		read[0].Rule.PaidDays.Should().BeEquivalentTo([DayOfWeek.Monday, DayOfWeek.Tuesday]);
		read[0].ActiveFrom.Should().Be("2026-01-01");
		read[0].DisabledOn.Should().BeNull();
	}

	/// <summary>
	/// Verifies that roadworks at points and events on a surface are copied and read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Works_Staged_ShouldRoundTrip()
	{
		WorkEntry[] rows = [ParkingDataRows.WorkAt("Pipes", ParkingDataRows.Inside), ParkingDataRows.EventOn("Market", ParkingDataRows.Outside)];

		var read = await RoundTripAsync(SourceKind.Works, rows, (stager, id, stream) => stager.StageWorksAsync(id, stream), reader => reader.ReadWorksAsync(new DataQuery()), "works");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering().Using<double>(context => context.Subject.Should().BeApproximately(context.Expectation, 1e-7)).WhenTypeIs<double>());
		read[0].Item.Kind.Should().Be(WorkKind.Works);
		read[1].Item.Kind.Should().Be(WorkKind.Event);
		read[1].StartsAt.Should().BeNull();
	}

	/// <summary>
	/// Verifies that car parks are copied and read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CarParks_Staged_ShouldRoundTrip()
	{
		CarPark[] rows = [ParkingDataRows.Park("Centre", ParkingDataRows.Inside), ParkingDataRows.Park("Far", ParkingDataRows.Outside)];

		var read = await RoundTripAsync(SourceKind.CarParks, rows, (stager, id, stream) => stager.StageCarParksAsync(id, stream), reader => reader.ReadCarParksAsync(new DataQuery()), "car_parks");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering().Using<double>(context => context.Subject.Should().BeApproximately(context.Expectation, 1e-7)).WhenTypeIs<double>());
	}

	/// <summary>
	/// Verifies that charging points are copied and read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChargingPoints_Staged_ShouldRoundTrip()
	{
		ChargingPoint[] rows = [ParkingDataRows.Charger(ParkingDataRows.Inside), ParkingDataRows.Charger(ParkingDataRows.Outside)];

		var read = await RoundTripAsync(SourceKind.Chargers, rows, (stager, id, stream) => stager.StageChargingPointsAsync(id, stream), reader => reader.ReadChargingPointsAsync(new DataQuery()), "charging_points");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering().Using<double>(context => context.Subject.Should().BeApproximately(context.Expectation, 1e-7)).WhenTypeIs<double>());
	}

	/// <summary>
	/// Verifies that the fingerprints of official documents are copied and read back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OfficialDocuments_Staged_ShouldRoundTrip()
	{
		SourceFingerprint[] rows = [ParkingDataRows.Document(new string('a', 64)), ParkingDataRows.Document(new string('b', 64))];

		var read = await RoundTripAsync(SourceKind.CityDocuments, rows, (stager, id, stream) => stager.StageOfficialDocumentsAsync(id, stream), reader => reader.ReadOfficialDocumentsAsync(new DataQuery()), "official_documents");

		read.Should().BeEquivalentTo(rows, options => options.WithStrictOrdering());
	}

	/// <summary>
	/// Verifies that the car models of two makes are copied with their years and counts, kept in order, and that reading one make
	/// gives only its models, the most registered first as they were staged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task VehicleModels_Staged_ShouldRoundTripAndBeReadByMake()
	{
		VehicleModelEntry[] rows =
		[
			new("tesla", "MODEL 3", 2019, 2026, 900),
			new("volkswagen", "GOLF", 1974, 2026, 5000),
			new("volkswagen", "ID.3", null, null, 300),
		];

		var read = await RoundTripAsync(SourceKind.VehicleModels, rows, (stager, id, stream) => stager.StageVehicleModelsAsync(id, stream), reader => reader.ReadVehicleModelsAsync(new DataQuery(), "volkswagen"), "reference_vehicle_models");

		read.Should().BeEquivalentTo(rows.Skip(1), options => options.WithStrictOrdering());
	}

	/// <summary>
	/// Verifies that the outlines of municipalities are copied with their codes, names and shapes, and that the same outlines give
	/// the same hash and a moved outline another.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AreaOutlines_Staged_ShouldKeepTheRowsAndHashThemByContent()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		AreaOutline[] rows = [ParkingDataRows.Outline("ixelles", "21009", 0, 0, 100, 100), ParkingDataRows.Outline("bruxelles", "21004", 100, 0, 200, 100)];
		var first = await SaveAndStageOutlinesAsync(connection, 1, rows);
		var second = await SaveAndStageOutlinesAsync(connection, 2, rows);
		var moved = await SaveAndStageOutlinesAsync(connection, 3, [rows[0], ParkingDataRows.Outline("bruxelles", "21004", 100, 0, 201, 100)]);

		second.Should().Be(first);
		moved.ContentHash.Should().NotBe(first.ContentHash);
		first.RowCount.Should().Be(2);
		(await CountAsync(connection, "area_outlines")).Should().Be(6);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var stored = await context.Set<AreaOutlineRow>().AsNoTracking().Where(row => row.Ordinal == 1).OrderBy(row => row.SnapshotId).ToListAsync();
		stored.Should().OnlyContain(row => row.AreaCode == "bruxelles" && row.NationalCode == "21004" && row.Shape.SRID == 3857);
	}
	#endregion

	#region Hash Tests
	/// <summary>
	/// Verifies that the same rows give the same count and hash in two snapshots.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Hash_ForTheSameRows_ShouldBeStable()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		ReservedSpace[] rows = [ParkingDataRows.Space(ParkingDataRows.Inside), ParkingDataRows.Space(ParkingDataRows.Outside, 9)];

		var first = await StageSpacesAsync(connection, 1, rows);
		var second = await StageSpacesAsync(connection, 2, rows);

		first.RowCount.Should().Be(2);
		second.Should().Be(first);
		first.ContentHash.Value.Should().MatchRegex("^[0-9a-f]{64}$");
	}

	/// <summary>
	/// Verifies that one changed row changes the hash.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Hash_ForOneChangedRow_ShouldDiffer()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var original = await StageSpacesAsync(connection, 1, [ParkingDataRows.Space(ParkingDataRows.Inside), ParkingDataRows.Space(ParkingDataRows.Outside, 9)]);

		var changed = await StageSpacesAsync(connection, 2, [ParkingDataRows.Space(ParkingDataRows.Inside), ParkingDataRows.Space(ParkingDataRows.Outside, 8)]);

		changed.RowCount.Should().Be(original.RowCount);
		changed.ContentHash.Should().NotBe(original.ContentHash);
	}

	/// <summary>
	/// Verifies that the same rows in another order give another hash, so the order of a snapshot is part of its content.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Hash_ForReorderedRows_ShouldDiffer()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var inside = ParkingDataRows.Space(ParkingDataRows.Inside);
		var outside = ParkingDataRows.Space(ParkingDataRows.Outside);

		var forward = await StageSpacesAsync(connection, 1, [inside, outside]);
		var backward = await StageSpacesAsync(connection, 2, [outside, inside]);

		backward.ContentHash.Should().NotBe(forward.ContentHash);
	}

	/// <summary>
	/// Verifies that an empty stream is staged as zero rows with a hash of its own.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Hash_ForNoRows_ShouldBeStagedAsZeroRows()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);

		var staged = await StageSpacesAsync(connection, 1, []);

		staged.RowCount.Should().Be(0);
		staged.ContentHash.Value.Should().HaveLength(64);
		(await CountAsync(connection, "reserved_spaces")).Should().Be(0);
	}
	#endregion

	#region Transaction Tests
	/// <summary>
	/// Verifies that a copy on the caller's transaction leaves no rows when the transaction is rolled back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Copy_OnARolledBackTransaction_ShouldLeaveNoRows()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, 1);
		using (var context = ParkingDataTestSupport.CreateContext(connection))
		{
			await using var transaction = await context.Database.BeginTransactionAsync();
			var staged = await new SnapshotRowStager(context).StageReservedSpacesAsync(snapshot.Id, ParkingDataRows.Stream([ParkingDataRows.Space(ParkingDataRows.Inside)]));
			staged.RowCount.Should().Be(1);
			await transaction.RollbackAsync();
		}

		(await CountAsync(connection, "reserved_spaces")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a copy on the caller's transaction is kept when the transaction is committed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Copy_OnACommittedTransaction_ShouldKeepTheRows()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, 1);
		using (var context = ParkingDataTestSupport.CreateContext(connection))
		{
			await using var transaction = await context.Database.BeginTransactionAsync();
			await new SnapshotRowStager(context).StageReservedSpacesAsync(snapshot.Id, ParkingDataRows.Stream([ParkingDataRows.Space(ParkingDataRows.Inside), ParkingDataRows.Space(ParkingDataRows.Outside)]));
			await transaction.CommitAsync();
		}

		(await CountAsync(connection, "reserved_spaces")).Should().Be(2);
	}

	/// <summary>
	/// Verifies that a stream that fails midway fails the copy and leaves no rows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Copy_WhenTheStreamFails_ShouldThrowAndLeaveNoRows()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, 1);
		using var context = ParkingDataTestSupport.CreateContext(connection);

		var act = async () => await new SnapshotRowStager(context).StageReservedSpacesAsync(snapshot.Id, FailingStream()).ConfigureAwait(false);

		await act.Should().ThrowAsync<InvalidOperationException>();
		(await CountAsync(connection, "reserved_spaces")).Should().Be(0);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stages the rows of one table into a new snapshot of a source, publishes it and reads the rows back.
	/// </summary>
	/// <typeparam name="T">The row type.</typeparam>
	/// <param name="source">The source of the snapshot.</param>
	/// <param name="rows">The rows to stage.</param>
	/// <param name="stage">Calls the stager method of the table.</param>
	/// <param name="read">Calls the reader method of the table.</param>
	/// <param name="table">The table the rows go to.</param>
	/// <returns>The rows as the reader gives them.</returns>
	private async Task<IReadOnlyList<T>> RoundTripAsync<T>(
		SourceKind source,
		IReadOnlyList<T> rows,
		Func<SnapshotRowStager, DatasetSnapshotId, IAsyncEnumerable<T>, Task<StagedRows>> stage,
		Func<PublishedDataReader, Task<PublishedRows<T>>> read,
		string table)
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server).ConfigureAwait(false);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, source, 1, ParkingDataRows.AreaOf(source)).ConfigureAwait(false);
		using (var write = ParkingDataTestSupport.CreateContext(connection))
		{
			var staged = await stage(new SnapshotRowStager(write), snapshot.Id, ParkingDataRows.Stream(rows)).ConfigureAwait(false);
			staged.RowCount.Should().Be(rows.Count);
		}

		(await CountAsync(connection, table).ConfigureAwait(false)).Should().Be(rows.Count);
		await PublishAsync(connection, source, snapshot).ConfigureAwait(false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var published = await read(new PublishedDataReader(context)).ConfigureAwait(false);
		return published.Rows;
	}

	/// <summary>
	/// Publishes a snapshot for the City of Brussels.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="source">The source of the snapshot.</param>
	/// <param name="snapshot">The snapshot.</param>
	/// <returns>A task that completes when the dataset is saved.</returns>
	private static async Task PublishAsync(string connection, SourceKind source, DatasetSnapshot snapshot)
	{
		var area = ParkingDataRows.AreaServing(source);
		area.PublishDataset(source, snapshot.Id, snapshot.RowCount, snapshot.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new CoverageAreaRepository(context).AddAsync(area).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Stages outlines into a new snapshot of the region and returns what the stager reported.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="seed">A number that makes the snapshot differ from another's.</param>
	/// <param name="rows">The outlines to stage.</param>
	/// <returns>The row count and hash.</returns>
	private static async Task<StagedRows> SaveAndStageOutlinesAsync(string connection, byte seed, IReadOnlyList<AreaOutline> rows)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.AreaOutlines, seed, AreaCode.Region).ConfigureAwait(false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new SnapshotRowStager(context).StageAreaOutlinesAsync(snapshot.Id, ParkingDataRows.Stream(rows)).ConfigureAwait(false);
	}

	/// <summary>
	/// Stages reserved spaces into a new snapshot and returns what the stager reported.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="seed">A number that makes the snapshot differ from another's.</param>
	/// <param name="rows">The rows to stage.</param>
	/// <returns>The row count and hash.</returns>
	private static async Task<StagedRows> StageSpacesAsync(string connection, byte seed, IReadOnlyList<ReservedSpace> rows)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, seed).ConfigureAwait(false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new SnapshotRowStager(context).StageReservedSpacesAsync(snapshot.Id, ParkingDataRows.Stream(rows)).ConfigureAwait(false);
	}

	/// <summary>
	/// Streams one row and then fails, as a broken upstream page would.
	/// </summary>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<ReservedSpace> FailingStream()
	{
		await Task.Yield();
		yield return ParkingDataRows.Space(ParkingDataRows.Inside);
		throw new InvalidOperationException("The upstream page failed.");
	}

	/// <summary>
	/// Counts the rows of a table.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="table">The table.</param>
	/// <returns>The number of rows.</returns>
	private static async Task<long> CountAsync(string connection, string table)
	{
		using var open = new NpgsqlConnection(connection);
		await open.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", open);
		return (long)(await command.ExecuteScalarAsync().ConfigureAwait(false))!;
	}
	#endregion
}
