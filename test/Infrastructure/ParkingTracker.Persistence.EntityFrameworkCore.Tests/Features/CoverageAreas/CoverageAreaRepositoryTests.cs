using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.CoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the coverage area tables and <see cref="CoverageAreaRepository"/> on a real PostGIS server (ADR-0025): the
///              round trip of an area with its schedules and published datasets, the version that grows with every change, the
///              unique code and the unique dataset per source, the concurrency token that refuses a second writer, and the
///              restricting foreign key that keeps a published snapshot from being deleted.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CoverageAreaRepositoryTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CoverageAreaRepositoryTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CoverageAreaRepositoryTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that an area with two schedules and a published dataset comes back as it was saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Area_WithSchedulesAndDataset_ShouldRoundTrip()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);
		var area = NewCity();
		area.ChangeSchedule(RefreshJob.Daily, Schedule("0 3 * * *", true), ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		area.ChangeSchedule(RefreshJob.CityDocuments, Schedule("0 */6 * * *", false), ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		area.PublishDataset(SourceKind.Zones, snapshot.Id, 100, snapshot.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		area.RecordRefreshFailure(SourceKind.Zones, FailureCode.SourceMissing, ParkingDataTestSupport.Start.AddHours(1));
		await SaveNewAsync(connection, area);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loaded = await new CoverageAreaRepository(read).FindByCodeAsync(area.Code);

		loaded.Should().NotBeNull();
		loaded.Id.Should().Be(area.Id);
		loaded.Kind.Should().Be(AreaKind.Municipality);
		loaded.Version.Should().Be(area.Version);
		loaded.Schedules.Should().BeEquivalentTo(area.Schedules);
		var dataset = loaded.Datasets.Should().ContainSingle().Which;
		dataset.Source.Should().Be(SourceKind.Zones);
		dataset.SnapshotId.Should().Be(snapshot.Id);
		dataset.RowCount.Should().Be(100);
		dataset.ContentHash.Should().Be(snapshot.ContentHash);
		dataset.VerifiedAtUtc.Should().Be(ParkingDataTestSupport.Start.UtcDateTime);
		dataset.LastFailureCode.Should().Be(FailureCode.SourceMissing);
		dataset.LastFailedAtUtc.Should().Be(ParkingDataTestSupport.Start.AddHours(1).UtcDateTime);
	}

	/// <summary>
	/// Verifies that the region round-trips with the kind that its code asks for and no schedule at all.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Region_WithoutSchedules_ShouldRoundTripWithEmptySchedules()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var region = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;
		await SaveNewAsync(connection, region);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loaded = await new CoverageAreaRepository(read).FindByIdAsync(region.Id);

		loaded.Should().NotBeNull();
		loaded.Kind.Should().Be(AreaKind.Region);
		loaded.Schedules.Should().BeEmpty();
		loaded.Datasets.Should().BeEmpty();
	}
	#endregion

	#region List Tests
	/// <summary>
	/// Verifies that every area is listed by code with its datasets, and that a listed area is not tracked by the context.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task List_WithTwoAreas_ShouldReturnThemByCodeWithTheirDatasetsAndUntracked()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);
		var city = NewCity();
		city.PublishDataset(SourceKind.Zones, snapshot.Id, 100, snapshot.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		await SaveNewAsync(connection, NewRegion());
		await SaveNewAsync(connection, city);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var areas = await new CoverageAreaRepository(read).ListAsync();

		areas.Select(area => area.Code.Value).Should().Equal("bruxelles", "region");
		areas[0].Datasets.Should().ContainSingle().Which.SnapshotId.Should().Be(snapshot.Id);
		read.ChangeTracker.Entries().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a database without areas lists none.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task List_WithoutAreas_ShouldReturnNone()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		using var read = ParkingDataTestSupport.CreateContext(connection);

		var areas = await new CoverageAreaRepository(read).ListAsync();

		areas.Should().BeEmpty();
	}
	#endregion

	#region Versioning Tests
	/// <summary>
	/// Verifies that every change of a loaded area, a schedule, a replaced dataset and a failure, is saved and raises the version.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Area_AfterEachStateChange_ShouldSaveWithAHigherVersion()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var first = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);
		var second = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 2);
		var area = NewCity();
		await SaveNewAsync(connection, area);
		var versions = new List<int> { area.Version };

		versions.Add(await ChangeAndSaveAsync(connection, area, loaded => loaded.ChangeSchedule(RefreshJob.Daily, Schedule("0 3 * * *", true), ParkingDataTestSupport.Start)));
		versions.Add(await ChangeAndSaveAsync(connection, area, loaded => loaded.ChangeSchedule(RefreshJob.Daily, Schedule("0 4 * * *", false), ParkingDataTestSupport.Start)));
		versions.Add(await ChangeAndSaveAsync(connection, area, loaded => loaded.PublishDataset(SourceKind.Zones, first.Id, 100, first.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start)));
		versions.Add(await ChangeAndSaveAsync(connection, area, loaded => loaded.PublishDataset(SourceKind.Zones, second.Id, 100, second.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start.AddDays(1))));
		versions.Add(await ChangeAndSaveAsync(connection, area, loaded => loaded.RecordRefreshFailure(SourceKind.Zones, FailureCode.GuardRejected, ParkingDataTestSupport.Start.AddDays(2))));

		versions.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loadedArea = await new CoverageAreaRepository(read).FindByIdAsync(area.Id);
		loadedArea!.Version.Should().Be(versions[^1]);
		loadedArea.Schedules[RefreshJob.Daily].CronExpression.Should().Be("0 4 * * *");
		loadedArea.Schedules[RefreshJob.Daily].Enabled.Should().BeFalse();
		var dataset = loadedArea.Datasets.Should().ContainSingle().Which;
		dataset.SnapshotId.Should().Be(second.Id);
		dataset.LastFailureCode.Should().Be(FailureCode.GuardRejected);
	}

	/// <summary>
	/// Verifies that two writers that loaded the same version cannot both save: the second save is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Area_ChangedByTwoWriters_ShouldRefuseTheSecondSave()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var area = NewCity();
		await SaveNewAsync(connection, area);
		using var firstContext = ParkingDataTestSupport.CreateContext(connection);
		using var secondContext = ParkingDataTestSupport.CreateContext(connection);
		var first = (await new CoverageAreaRepository(firstContext).FindByIdAsync(area.Id))!;
		var second = (await new CoverageAreaRepository(secondContext).FindByIdAsync(area.Id))!;
		first.ChangeSchedule(RefreshJob.Daily, Schedule("0 3 * * *", true), ParkingDataTestSupport.Start);
		second.ChangeSchedule(RefreshJob.Daily, Schedule("0 5 * * *", true), ParkingDataTestSupport.Start);
		await firstContext.SaveChangesAsync();

		var act = async () => await secondContext.SaveChangesAsync().ConfigureAwait(false);

		await act.Should().ThrowAsync<DbUpdateConcurrencyException>();
	}
	#endregion

	#region Constraint Tests
	/// <summary>
	/// Verifies that a second area with the same code is refused by the unique index.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Area_WithTheCodeOfAnotherArea_ShouldBeRefused()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await SaveNewAsync(connection, NewCity());

		var act = async () => await SaveNewAsync(connection, NewCity()).ConfigureAwait(false);

		var failure = await act.Should().ThrowAsync<DbUpdateException>();
		failure.Which.InnerException.Should().BeOfType<PostgresException>().Which.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
	}

	/// <summary>
	/// Verifies that the snapshot an area publishes cannot be deleted while it is served.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PublishedSnapshot_Deleted_ShouldBeRefused()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);
		var area = NewCity();
		area.PublishDataset(SourceKind.Zones, snapshot.Id, 100, snapshot.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start);
		await SaveNewAsync(connection, area);
		using var connectionToDatabase = new NpgsqlConnection(connection);
		await connectionToDatabase.OpenAsync();
		using var delete = new NpgsqlCommand("DELETE FROM dataset_snapshots", connectionToDatabase);

		var act = async () => await delete.ExecuteNonQueryAsync().ConfigureAwait(false);

		(await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the City of Brussels area.
	/// </summary>
	/// <returns>The area.</returns>
	private static CoverageArea NewCity() => CoverageArea.Create(AreaCode.Create("bruxelles").Value, AreaKind.Municipality).Value;

	/// <summary>
	/// Makes the region without datasets.
	/// </summary>
	/// <returns>The region.</returns>
	private static CoverageArea NewRegion() => CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;

	/// <summary>
	/// Builds a schedule.
	/// </summary>
	/// <param name="cron">The cron expression.</param>
	/// <param name="enabled">Whether the job runs.</param>
	/// <returns>The schedule.</returns>
	private static RefreshSchedule Schedule(string cron, bool enabled) => RefreshSchedule.Create(cron, enabled).Value;

	/// <summary>
	/// Saves a new area.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="area">The area.</param>
	/// <returns>A task that completes when the area is saved.</returns>
	private static async Task SaveNewAsync(string connection, CoverageArea area)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new CoverageAreaRepository(context).AddAsync(area).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Loads an area in a context of its own, changes it, saves it and returns the version it was saved with.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="area">The area, whose identifier says which one to load.</param>
	/// <param name="change">The change to make on the loaded area.</param>
	/// <returns>The version after the save.</returns>
	private static async Task<int> ChangeAndSaveAsync(string connection, CoverageArea area, Action<CoverageArea> change)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var loaded = (await new CoverageAreaRepository(context).FindByIdAsync(area.Id).ConfigureAwait(false))!;
		change(loaded);
		await context.SaveChangesAsync().ConfigureAwait(false);
		return loaded.Version;
	}
	#endregion
}
