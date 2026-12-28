using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the roadworks refresh of the region (architecture 5.6) through the real host, the recorded upstream and a real
///              database under the rights of <c>pt_jobs</c>: the sites and then the traffic events are published as one works dataset;
///              when the events fail nothing is published; an empty answer is refused by the works guard; and a drop of forty-five
///              percent, which the works guard allows, is published.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RoadworksRefreshPipelineTests
{
	#region Constants
	/// <summary>
	/// The reference data sets the start of the host publishes before any run.
	/// </summary>
	private const int ReferenceSets = 5;
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RoadworksRefreshPipelineTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RoadworksRefreshPipelineTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that the sites are read before the events and that both end in one published works dataset.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_ShouldPublishRoadworksThenEventsAsOneWorksDataset()
	{
		var upstream = new RecordedUpstreamHandler().WithWorks();
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRoadworksAsync();

		result.IsSuccess.Should().BeTrue();
		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'Works'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'Works' AND \"Status\" = 'Published'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM works")).Should().Be(result.Value.Rows[ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.SourceKind.Works]);
		(await host.CountAsync("SELECT count(*) FROM works")).Should().BeGreaterThanOrEqualTo(3);
		var requested = upstream.Requested.Select(address => address.Query).ToList();
		requested.FindIndex(query => query.Contains("chantiers_actu", StringComparison.Ordinal)).Should().BeLessThan(requested.FindIndex(query => query.Contains("bm_traffic", StringComparison.Ordinal)));
		(await host.OutboxAsync("DatasetPublished")).Should().Be(1 + ReferenceSets, "the works dataset and the five reference sets the start seeded");
	}

	/// <summary>
	/// Verifies that a failing events layer publishes nothing, not even the sites that were read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenEventsFail_ShouldPublishNothing()
	{
		var upstream = new RecordedUpstreamHandler().WithWorks().Forget("events").Status("events", 0, System.Net.HttpStatusCode.InternalServerError);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRoadworksAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Mobility.Unavailable");
		(await host.CountAsync("SELECT count(*) FROM works")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that two empty layers are refused by the guard and the works published before stay served.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithBothLayersEmpty_ShouldApplyTheWorksGuard()
	{
		var upstream = new RecordedUpstreamHandler().WithWorks();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRoadworksAsync();
		var before = await host.CountAsync("SELECT count(*) FROM works");
		_ = upstream.Forget("roadworks").Page("roadworks", 0, UpstreamFixtures.Collection()).Forget("events").Page("events", 0, UpstreamFixtures.Collection());

		var result = await host.RunRoadworksAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.GuardRejected");
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Rejected' AND \"Source\" = 'Works'")).Should().Be(1);
		(await host.CountAsync("SELECT \"RowCount\" FROM published_datasets WHERE \"Source\" = 'Works'")).Should().Be(before);
	}

	/// <summary>
	/// Verifies that a drop of forty-five percent (twenty sites to eleven) is published for the works, whose roadworks change in bursts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithAFortyFivePercentDrop_ShouldPublish()
	{
		var sites = Enumerable.Range(0, 20).Select(index => UpstreamFixtures.Site($"Site {index}")).ToArray();
		var upstream = new RecordedUpstreamHandler()
			.Page("roadworks", 0, UpstreamFixtures.Collection(sites[..2]))
			.Page("roadworks", 2, UpstreamFixtures.Collection(sites[2..4]))
			.Page("roadworks", 4, UpstreamFixtures.Collection(sites[4..6]))
			.Page("roadworks", 6, UpstreamFixtures.Collection(sites[6..8]))
			.Page("roadworks", 8, UpstreamFixtures.Collection(sites[8..10]))
			.Page("roadworks", 10, UpstreamFixtures.Collection(sites[10..12]))
			.Page("roadworks", 12, UpstreamFixtures.Collection(sites[12..14]))
			.Page("roadworks", 14, UpstreamFixtures.Collection(sites[14..16]))
			.Page("roadworks", 16, UpstreamFixtures.Collection(sites[16..18]))
			.Page("roadworks", 18, UpstreamFixtures.Collection(sites[18..20]))
			.Page("roadworks", 20, UpstreamFixtures.Collection())
			.Page("events", 0, UpstreamFixtures.Collection());
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRoadworksAsync();
		_ = upstream.Forget("roadworks").Page("roadworks", 0, UpstreamFixtures.Collection(sites[..2]));
		for (var start = 2; start < 10; start += 2)
		{
			_ = upstream.Page("roadworks", start, UpstreamFixtures.Collection(sites[start..(start + 2)]));
		}

		_ = upstream.Page("roadworks", 10, UpstreamFixtures.Collection(sites[10]));

		var result = await host.RunRoadworksAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT \"RowCount\" FROM published_datasets WHERE \"Source\" = 'Works'")).Should().Be(11);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'Works' AND \"Status\" = 'Rejected'")).Should().Be(0);
	}
	#endregion
}
