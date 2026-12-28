using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="PublicationTransactions"/> and the deferrable row keys on a real PostGIS server (ADR-0025): the
///              ten row keys are deferrable and the key of the published dataset is not; rows copied before their snapshot commit
///              once the snapshot is saved in the same transaction and fail the commit without it; discarding the rows keeps the
///              transaction and the lock; a transaction disposed without a commit leaves nothing; and a second publication of the
///              same area waits until the first one ends.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class PublicationTransactionsTests
{
	#region Static Instances
	/// <summary>
	/// The tables whose snapshot key is deferrable.
	/// </summary>
	private static readonly string[] RowTables =
	[
		"zone_surfaces", "reserved_spaces", "sector_mailles", "address_points", "parking_rules", "works", "car_parks", "charging_points", "official_documents", "area_outlines",
		"reference_municipalities", "reference_city_sectors", "reference_tolerance_sectors", "reference_vehicle_makes", "reference_vehicle_models", "reference_lez_rules",
	];
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublicationTransactionsTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public PublicationTransactionsTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Key Tests
	/// <summary>
	/// Verifies that the snapshot key of each of the ten row tables is deferrable and that the key of the published dataset is not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RowKeys_ShouldBeDeferrableAndThePublishedDatasetKeyShouldNot()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);

		var deferrable = await ScalarAsync(connection, "SELECT string_agg(conrelid::regclass::text, ',' ORDER BY conrelid::regclass::text) FROM pg_constraint WHERE contype = 'f' AND confrelid = 'dataset_snapshots'::regclass AND condeferrable");
		var immediate = await ScalarAsync(connection, "SELECT string_agg(conrelid::regclass::text, ',') FROM pg_constraint WHERE contype = 'f' AND confrelid = 'dataset_snapshots'::regclass AND NOT condeferrable");

		deferrable.Should().Be(string.Join(',', RowTables.Order(StringComparer.Ordinal)));
		immediate.Should().Be("published_datasets");
	}
	#endregion

	#region Transaction Tests
	/// <summary>
	/// Verifies that rows copied before their snapshot commit when the snapshot is saved in the same transaction.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Commit_WithRowsCopiedBeforeTheirSnapshot_ShouldKeepBoth()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await using var context = ParkingDataTestSupport.CreateContext(connection);
		var transaction = (await new PublicationTransactions(context).BeginAsync(AreaCode.Region, CancellationToken.None)).Value;
		var snapshot = await StageWithSnapshotAsync(context);

		await transaction.CommitAsync(CancellationToken.None);

		(await ScalarAsync(connection, "SELECT count(*) FROM car_parks")).Should().Be(1L);
		(await ScalarAsync(connection, "SELECT count(*) FROM dataset_snapshots")).Should().Be(1L);
		(await ScalarAsync(connection, $"SELECT count(*) FROM car_parks WHERE \"SnapshotId\" = '{snapshot.Id.Value}'")).Should().Be(1L);
	}

	/// <summary>
	/// Verifies that the commit fails when rows were copied and their snapshot was never saved, and that no row is left.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Commit_WithRowsAndNoSnapshot_ShouldFailOnTheKey()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await using var context = ParkingDataTestSupport.CreateContext(connection);
		var transaction = (await new PublicationTransactions(context).BeginAsync(AreaCode.Region, CancellationToken.None)).Value;
		_ = await new SnapshotRowStager(context).StageCarParksAsync(DatasetSnapshotId.New(), ParkingDataRows.Stream([ParkingDataRows.Park("A", ParkingDataRows.Inside)]));

		var act = async () => await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);

		(await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
		(await ScalarAsync(connection, "SELECT count(*) FROM car_parks")).Should().Be(0L);
	}

	/// <summary>
	/// Verifies that discarding the rows removes them, keeps the transaction usable, and a later copy and snapshot still commit.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DiscardRows_ShouldRemoveTheRowsAndKeepTheTransaction()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await using var context = ParkingDataTestSupport.CreateContext(connection);
		var transaction = (await new PublicationTransactions(context).BeginAsync(AreaCode.Region, CancellationToken.None)).Value;
		_ = await new SnapshotRowStager(context).StageCarParksAsync(DatasetSnapshotId.New(), ParkingDataRows.Stream([ParkingDataRows.Park("A", ParkingDataRows.Inside)]));

		await transaction.DiscardRowsAsync(CancellationToken.None);
		_ = await StageWithSnapshotAsync(context);
		await transaction.CommitAsync(CancellationToken.None);

		(await ScalarAsync(connection, "SELECT count(*) FROM car_parks")).Should().Be(1L);
	}

	/// <summary>
	/// Verifies that a transaction disposed without a commit leaves no row and no snapshot.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_WithoutACommit_ShouldRollBackEverything()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await using var context = ParkingDataTestSupport.CreateContext(connection);
		var transaction = (await new PublicationTransactions(context).BeginAsync(AreaCode.Region, CancellationToken.None)).Value;
		_ = await StageWithSnapshotAsync(context);

		await transaction.DisposeAsync();

		(await ScalarAsync(connection, "SELECT count(*) FROM car_parks")).Should().Be(0L);
		(await ScalarAsync(connection, "SELECT count(*) FROM dataset_snapshots")).Should().Be(0L);
	}

	/// <summary>
	/// Verifies that a second publication of an existing area waits for the first one to end.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Begin_WhileAnotherPublicationOfTheAreaIsOpen_ShouldWaitForIt()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await using (var seed = ParkingDataTestSupport.CreateContext(connection))
		{
			await new CoverageAreaRepository(seed).AddAsync(CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value);
			await seed.SaveChangesAsync();
		}

		await using var first = ParkingDataTestSupport.CreateContext(connection);
		await using var second = ParkingDataTestSupport.CreateContext(connection);
		var firstTransaction = (await new PublicationTransactions(first).BeginAsync(AreaCode.Region, CancellationToken.None)).Value;
		var waiting = new PublicationTransactions(second).BeginAsync(AreaCode.Region, CancellationToken.None);

		await Task.Delay(TimeSpan.FromMilliseconds(700));
		waiting.IsCompleted.Should().BeFalse();
		await firstTransaction.CommitAsync(CancellationToken.None);
		var secondTransaction = (await waiting.WaitAsync(TimeSpan.FromSeconds(20))).Value;

		await secondTransaction.DisposeAsync();
	}

	/// <summary>
	/// Verifies that a lock that is still held when the lock wait ends fails the second publication as a busy area, a transient failure, and that the first keeps its lock.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Begin_WhenTheLockWaitEndsFirst_ShouldFailAsAreaBusy()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await SeedRegionAsync(connection);
		await using var first = ParkingDataTestSupport.CreateContext(connection);
		await using var second = ParkingDataTestSupport.CreateContext(connection);
		var held = (await new PublicationTransactions(first).BeginAsync(AreaCode.Region, CancellationToken.None)).Value;

		var result = await new PublicationTransactions(second, TimeSpan.FromSeconds(1)).BeginAsync(AreaCode.Region, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(PublicationErrors.AreaBusyCode);
		await held.DisposeAsync();
	}

	/// <summary>
	/// Verifies that when the command times out on the client before the server ends the lock wait, the result is the same busy area and not an exception, and that the default lock wait is below the default command timeout.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Begin_WhenTheCommandTimesOutDuringTheLockWait_ShouldFailAsAreaBusy()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await SeedRegionAsync(connection);
		await using var first = ParkingDataTestSupport.CreateContext(connection);
		await using var second = ParkingDataTestSupport.CreateContext(connection + ";Command Timeout=1");
		var held = (await new PublicationTransactions(first).BeginAsync(AreaCode.Region, CancellationToken.None)).Value;

		var result = await new PublicationTransactions(second, TimeSpan.FromSeconds(20)).BeginAsync(AreaCode.Region, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(PublicationErrors.AreaBusyCode);
		PublicationTransactions.DefaultLockTimeout.Should().BeLessThan(TimeSpan.FromSeconds(30));
		await held.DisposeAsync();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds the region area so that its row can be locked.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <returns>A task that completes when the area is saved.</returns>
	private static async Task SeedRegionAsync(string connection)
	{
		using var seed = ParkingDataTestSupport.CreateContext(connection);
		await new CoverageAreaRepository(seed).AddAsync(CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value).ConfigureAwait(false);
		_ = await seed.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Copies one car park under a new identifier and saves its snapshot through the context, as the publication does.
	/// </summary>
	/// <param name="context">The context with the open transaction.</param>
	/// <returns>The saved snapshot.</returns>
	private static async Task<DatasetSnapshot> StageWithSnapshotAsync(ParkingDataDbContext context)
	{
		var id = DatasetSnapshotId.New();
		var staged = await new SnapshotRowStager(context).StageCarParksAsync(id, ParkingDataRows.Stream([ParkingDataRows.Park("A", ParkingDataRows.Inside)])).ConfigureAwait(false);
		var snapshot = DatasetSnapshot.Stage(id, AreaCode.Region, SourceKind.CarParks, staged.ContentHash, staged.RowCount, ParkingDataTestSupport.Start).Value;
		await new DatasetSnapshotRepository(context).AddAsync(snapshot).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
		return snapshot;
	}

	/// <summary>
	/// Runs a query as the owner and returns its first value.
	/// </summary>
	/// <param name="connectionString">The connection string.</param>
	/// <param name="sql">The query.</param>
	/// <returns>The first value, or <see langword="null"/>.</returns>
	private static async Task<object?> ScalarAsync(string connectionString, string sql)
	{
		using var connection = new NpgsqlConnection(connectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(sql, connection);
		var value = await command.ExecuteScalarAsync().ConfigureAwait(false);
		return value is DBNull ? null : value;
	}
	#endregion
}
