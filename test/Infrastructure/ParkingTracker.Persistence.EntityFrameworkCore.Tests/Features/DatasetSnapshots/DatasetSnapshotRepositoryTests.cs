using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the <c>dataset_snapshots</c> table and <see cref="DatasetSnapshotRepository"/> on a real PostGIS server
///              (ADR-0025): a staged snapshot round-trips, and each move through the status machine is saved with a higher version,
///              including the rejection code of a rejected snapshot.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class DatasetSnapshotRepositoryTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DatasetSnapshotRepositoryTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public DatasetSnapshotRepositoryTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that a staged snapshot comes back as it was saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Snapshot_Staged_ShouldRoundTrip()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.AddressPoints, 7);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loaded = await new DatasetSnapshotRepository(read).FindByIdAsync(snapshot.Id);

		loaded.Should().NotBeNull();
		loaded.AreaCode.Value.Should().Be("bruxelles");
		loaded.Source.Should().Be(SourceKind.AddressPoints);
		loaded.Status.Should().Be(SnapshotStatus.Staged);
		loaded.RowCount.Should().Be(100);
		loaded.ContentHash.Should().Be(snapshot.ContentHash);
		loaded.FetchedAtUtc.Should().Be(ParkingDataTestSupport.Start.UtcDateTime);
		loaded.RejectionCode.Should().BeNull();
		loaded.Version.Should().Be(snapshot.Version);
	}
	#endregion

	#region Versioning Tests
	/// <summary>
	/// Verifies that the way to publication is saved step by step, each with a higher version.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Snapshot_AfterEachStatusChange_ShouldSaveWithAHigherVersion()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);
		var versions = new List<int> { snapshot.Version };

		versions.Add(await ChangeAndSaveAsync(connection, snapshot.Id, loaded => loaded.MarkValidated()));
		versions.Add(await ChangeAndSaveAsync(connection, snapshot.Id, loaded => loaded.MarkPublished()));
		versions.Add(await ChangeAndSaveAsync(connection, snapshot.Id, loaded => loaded.MarkSuperseded()));

		versions.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loaded = await new DatasetSnapshotRepository(read).FindByIdAsync(snapshot.Id);
		loaded!.Status.Should().Be(SnapshotStatus.Superseded);
		loaded.Version.Should().Be(versions[^1]);
	}

	/// <summary>
	/// Verifies that a rejected snapshot keeps its rejection code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Snapshot_Rejected_ShouldKeepTheRejectionCode()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);

		await ChangeAndSaveAsync(connection, snapshot.Id, loaded => loaded.Reject(FailureCode.GuardRejected));

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loaded = await new DatasetSnapshotRepository(read).FindByIdAsync(snapshot.Id);
		loaded!.Status.Should().Be(SnapshotStatus.Rejected);
		loaded.RejectionCode.Should().Be(FailureCode.GuardRejected);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Loads a snapshot in a context of its own, changes it, saves it and returns the version it was saved with.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="id">The identifier of the snapshot.</param>
	/// <param name="change">The change to make on the loaded snapshot.</param>
	/// <returns>The version after the save.</returns>
	private static async Task<int> ChangeAndSaveAsync(string connection, DatasetSnapshotId id, Action<DatasetSnapshot> change)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var loaded = (await new DatasetSnapshotRepository(context).FindByIdAsync(id).ConfigureAwait(false))!;
		change(loaded);
		await context.SaveChangesAsync().ConfigureAwait(false);
		return loaded.Version;
	}
	#endregion
}
