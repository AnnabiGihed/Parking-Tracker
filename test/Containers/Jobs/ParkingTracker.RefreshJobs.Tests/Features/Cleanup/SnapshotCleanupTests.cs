using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.RefreshJobs.Features.Cleanup;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Cleanup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the cleanup of expired snapshots and runs (architecture 5.6) through the real host and a database under the
///              rights of <c>pt_jobs</c>: a superseded snapshot goes seven days after its replacement together with its rows, a
///              snapshot that is published or too recent stays, a rejected one goes after thirty days, and a run goes after four hundred
///              days with its steps.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class SnapshotCleanupTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SnapshotCleanupTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public SnapshotCleanupTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Cleanup Tests
	/// <summary>
	/// Verifies that old superseded and rejected snapshots go with their rows, the published snapshot stays, and an old run goes with its steps.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_ShouldDeleteExpiredSnapshotsAndRunsAndKeepThePublishedOnes()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRegionAsync();
		_ = upstream.Forget("chargers").Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("E"), UpstreamFixtures.Charger("F"))).Page("chargers", 2, UpstreamFixtures.Collection(UpstreamFixtures.Charger("G"), UpstreamFixtures.Charger("H"))).Page("chargers", 4, UpstreamFixtures.Collection());
		_ = await host.RunRegionAsync();
		_ = upstream.Forget("chargers").Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("Z")));
		_ = await host.RunRegionAsync();
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Superseded'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Rejected'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(9);
		await host.Harness.ExecuteAsync("UPDATE dataset_snapshots SET \"FetchedAtUtc\" = now() - interval '20 days' WHERE \"Status\" = 'Superseded'");
		await host.Harness.ExecuteAsync("UPDATE dataset_snapshots SET \"FetchedAtUtc\" = now() - interval '10 days' WHERE \"Status\" = 'Published' AND \"Source\" = 'Chargers'");
		await host.Harness.ExecuteAsync("UPDATE dataset_snapshots SET \"FetchedAtUtc\" = now() - interval '40 days' WHERE \"Status\" = 'Rejected'");
		await host.Harness.ExecuteAsync("UPDATE refresh_runs SET \"StartedAtUtc\" = now() - interval '500 days' WHERE \"Id\" = (SELECT \"Id\" FROM refresh_runs ORDER BY \"StartedAtUtc\" LIMIT 1)");

		using (var scope = host.Services.CreateScope())
		{
			await scope.ServiceProvider.GetRequiredService<SnapshotCleanupJob>().RunAsync(CancellationToken.None);
		}

		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Superseded'")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Rejected'")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Published' AND \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(5, "the reference sets the start seeded are not counted");
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(4);
		(await host.CountAsync("SELECT count(*) FROM refresh_runs")).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM source_fetches")).Should().Be(10);
	}

	/// <summary>
	/// Verifies that a superseded snapshot replaced less than seven days ago stays.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithASnapshotSupersededRecently_ShouldKeepIt()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRegionAsync();
		_ = upstream.Forget("chargers").Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("E"), UpstreamFixtures.Charger("F"))).Page("chargers", 2, UpstreamFixtures.Collection(UpstreamFixtures.Charger("G"), UpstreamFixtures.Charger("H"))).Page("chargers", 4, UpstreamFixtures.Collection());
		_ = await host.RunRegionAsync();
		await host.Harness.ExecuteAsync("UPDATE dataset_snapshots SET \"FetchedAtUtc\" = now() - interval '20 days' WHERE \"Status\" = 'Superseded'");
		await host.Harness.ExecuteAsync("UPDATE dataset_snapshots SET \"FetchedAtUtc\" = now() - interval '3 days' WHERE \"Status\" = 'Published' AND \"Source\" = 'Chargers'");

		using (var scope = host.Services.CreateScope())
		{
			await scope.ServiceProvider.GetRequiredService<SnapshotCleanupJob>().RunAsync(CancellationToken.None);
		}

		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Superseded'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(8);
	}
	#endregion
}
