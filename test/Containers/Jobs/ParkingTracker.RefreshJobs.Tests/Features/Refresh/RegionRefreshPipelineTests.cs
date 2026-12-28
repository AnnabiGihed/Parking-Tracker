using System.Net;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the daily refresh of the region (architecture 5.6) through the real host, the recorded upstream and a real
///              database under the rights of <c>pt_jobs</c>: the sources are published with their rows, steps and events; paging asks for
///              each page once in key order and stops on a short or empty page; an unchanged rerun stores no new rows; a failed source
///              keeps the previous data and the others still publish; the guard keeps a refused snapshot; and a timeout, a bad answer, a
///              page limit and an oversized answer fail with their codes, transient or not as the retry policy needs.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RegionRefreshPipelineTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RegionRefreshPipelineTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RegionRefreshPipelineTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that a run with the recorded pages publishes the rules, the car parks, the chargers, the municipality outlines and the mailles with their rows, steps and events.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithRecordedPages_ShouldPublishRulesCarParksChargersOutlinesAndMaillesAndSucceed()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		var before = await host.CountAsync("SELECT count(*) FROM \"OutboxMessages\"");

		var result = await host.RunRegionAsync();

		result.IsSuccess.Should().BeTrue();
		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(5);
		(await host.CountAsync("SELECT count(*) FROM parking_rules")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM car_parks")).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(4);
		(await host.CountAsync("SELECT count(*) FROM charging_points WHERE \"Ordinal\" = 3")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM area_outlines")).Should().Be(19);
		(await host.CountAsync("SELECT count(*) FROM area_outlines WHERE \"AreaCode\" = 'bruxelles' AND \"NationalCode\" = '21004'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM sector_mailles")).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM source_fetches WHERE \"Outcome\" = 'Published' AND \"Requests\" > 0 AND \"Bytes\" > 0")).Should().Be(5);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Published' AND \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(5);
		(await host.OutboxAsync("DatasetPublished")).Should().Be(5 + 5, "five datasets of the region and the five reference sources the start seeded");
		(await host.OutboxAsync("RefreshRunSucceeded")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM \"OutboxMessages\"")).Should().Be(before + 7);
	}

	/// <summary>
	/// Verifies that a layer of several pages is requested page by page, each page once, in key order, and that the download stops on an empty page.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithChargersOverSeveralPages_ShouldRequestEachPageOnceInKeyOrder()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());

		_ = await host.RunRegionAsync();

		var chargers = host.Upstream.Requested.Where(address => address.ToString().Contains("bm_equipment:evse", StringComparison.Ordinal)).Select(address => address.Query).ToList();
		chargers.Should().HaveCount(3);
		chargers.Select(query => query.Contains("sortBy=gid+ASC", StringComparison.Ordinal)).Should().AllBeEquivalentTo(true);
		chargers.Select(query => query.Split("startIndex=")[1].Split('&')[0]).Should().Equal("0", "2", "4");
		host.Upstream.Requested.Should().HaveCount(11);
	}

	/// <summary>
	/// Verifies that a short page ends a layer without another request.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenAPageIsShort_ShouldAskForTheNextOneAndStopOnAnEmptyOne()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("A")));
		await using var host = await PipelineHost.StartAsync(server, upstream);

		_ = await host.RunRegionAsync();

		upstream.Requested.Count(address => address.ToString().Contains("bm_equipment:evse", StringComparison.Ordinal)).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that a service that caps its pages below the size asked for is read to the end: the next page starts after the features received, and only an empty page ends the layer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheServiceCapsPagesBelowThePageSize_ShouldReadEveryFeature()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers")
			.Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("A")))
			.Page("chargers", 1, UpstreamFixtures.Collection(UpstreamFixtures.Charger("B")))
			.Page("chargers", 2, UpstreamFixtures.Collection(UpstreamFixtures.Charger("C")))
			.Page("chargers", 3, UpstreamFixtures.Collection());
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(3);
		upstream.Requested.Where(address => address.ToString().Contains("bm_equipment:evse", StringComparison.Ordinal)).Select(address => address.Query.Split("startIndex=")[1].Split('&')[0]).Should().Equal("0", "1", "2", "3");
	}

	/// <summary>
	/// Verifies that a second run with the same answers verifies the datasets unchanged and stores no new snapshot or row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_Twice_WithTheSameAnswers_ShouldVerifyUnchangedAndStoreNoNewRows()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		_ = await host.RunRegionAsync();
		var verified = await host.Harness.ScalarAsync("SELECT min(\"VerifiedAtUtc\") FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')");
		await Task.Delay(TimeSpan.FromMilliseconds(50));

		var second = await host.RunRegionAsync();

		second.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(5);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(4);
		(await host.CountAsync("SELECT count(*) FROM source_fetches WHERE \"Outcome\" = 'Unchanged'")).Should().Be(5);
		(await host.Harness.ScalarAsync("SELECT min(\"VerifiedAtUtc\") FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().NotBe(verified);
	}

	/// <summary>
	/// Verifies that a source that fails does not stop the others.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenOneSourceFails_ShouldStillPublishTheOthers()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("carparks").Status("carparks", 0, HttpStatusCode.InternalServerError);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(4);
	}

	/// <summary>
	/// Verifies that an outline with an unknown national code fails the outlines source as a bad response and publishes no outline,
	/// while the other sources still publish.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenAnOutlineHasAnUnknownNationalCode_ShouldFailTheOutlinesAndKeepTheOthers()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("outlines").Page("outlines", 0, UpstreamFixtures.Collection(UpstreamFixtures.Outline("21004", "Bruxelles"), UpstreamFixtures.Outline("99999", "Elsewhere")));
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		(await host.CountAsync("SELECT count(*) FROM area_outlines")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(4);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'AreaOutlines'")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that an answer missing a municipality, or naming one twice, fails the outlines source as a bad response and
	/// publishes no outline: a box over the missing municipality would otherwise be answered with no rows instead of refused.
	/// </summary>
	/// <param name="duplicate">Whether the left-out municipality is replaced by a second copy of another one.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Run_WhenTheOutlinesAreIncomplete_ShouldFailTheOutlinesAndKeepTheOthers(bool duplicate)
	{
		string[] outlines = duplicate ? [.. UpstreamFixtures.Outlines("21009"), UpstreamFixtures.Outline("21004", "Again")] : UpstreamFixtures.Outlines("21009");
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("outlines").Page("outlines", 0, UpstreamFixtures.Collection(outlines)).Page("outlines", outlines.Length, UpstreamFixtures.Collection());
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		(await host.CountAsync("SELECT count(*) FROM area_outlines")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'AreaOutlines'")).Should().Be(0);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a 500 fails the source as unavailable, which is transient, and keeps the chargers published before.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenChargersAnswer500_ShouldFailWithMobilityUnavailableKeepThePreviousChargersAndBeTransient()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRegionAsync();
		_ = upstream.Forget("chargers").Status("chargers", 0, HttpStatusCode.InternalServerError);

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		var codes = result.Value.StepFailures.Select(code => code.Value).ToList();
		codes.Should().Equal("Mobility.Unavailable");
		result.Value.StepFailures.Should().OnlyContain(code => TransientFailures.IsTransient(code));
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(4);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"LastFailureCode\" = 'Mobility.Unavailable'")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that a page that does not answer within the limit fails the source with a timeout, which is transient.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenAPageTimesOut_ShouldFailWithMobilityTimeoutAndBeTransient()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Silence("chargers", 0);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Mobility.Timeout");
		result.Value.StepFailures.Should().OnlyContain(code => TransientFailures.IsTransient(code));
	}

	/// <summary>
	/// Verifies that an answer that is not a feature collection fails the source as a bad answer, which is not transient.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenRulesAreMalformed_ShouldFailWithBadResponseAndNotBeTransient()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("rules").Page("rules", 0, "<html>not json</html>");
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("ParkingRules.BadResponse");
		result.Value.StepFailures.Should().OnlyContain(code => !TransientFailures.IsTransient(code));
	}

	/// <summary>
	/// Verifies that a status that is not worth retrying fails the source as refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenAPageIsNotFound_ShouldFailWithMobilityRefusedAndNotBeTransient()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("carparks");
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Mobility.Refused");
		result.Value.StepFailures.Should().OnlyContain(code => !TransientFailures.IsTransient(code));
	}

	/// <summary>
	/// Verifies that the second page failing keeps no row of the first page.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheSecondPageFails_ShouldKeepNoRowOfTheFirstPage()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers")
			.Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("A"), UpstreamFixtures.Charger("B")))
			.Status("chargers", 2, HttpStatusCode.ServiceUnavailable);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		_ = await host.RunRegionAsync();

		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'Chargers'")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that more pages than the limit fail the source with the page limit code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_OverThePageLimit_ShouldFailWithRefreshPageLimit()
	{
		var full = UpstreamFixtures.Collection(UpstreamFixtures.Charger("A"), UpstreamFixtures.Charger("B"));
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("chargers").Endless("chargers", full, 2, 5);
		await using var host = await PipelineHost.StartAsync(server, upstream, maxPages: 3);

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.PageLimit");
		result.Value.StepFailures.Should().OnlyContain(code => !TransientFailures.IsTransient(code));
		upstream.Requested.Count(address => address.ToString().Contains("bm_equipment:evse", StringComparison.Ordinal)).Should().Be(4);
	}

	/// <summary>
	/// Verifies that an answer larger than the limit fails the source with the too-large code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithAnOversizedAnswer_ShouldFailWithResponseTooLarge()
	{
		var padding = new string('x', 1_100_000);
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("carparks").Page("carparks", 0, UpstreamFixtures.Collection(UpstreamFixtures.CarPark(padding)));
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.ResponseTooLarge");
	}
	#endregion

	#region Guard Tests
	/// <summary>
	/// Verifies that an empty first answer keeps a rejected snapshot with no rows, records the failure and raises the rejection event.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenCarParksAreEmpty_ShouldKeepARejectedSnapshotAndRecordTheFailure()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().Forget("carparks").Page("carparks", 0, UpstreamFixtures.Collection());
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.GuardRejected");
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Rejected' AND \"Source\" = 'CarParks' AND \"RowCount\" = 0")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'CarParks'")).Should().Be(0);
		(await host.OutboxAsync("DatasetRejected")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that chargers that drop beyond the guard are rejected, with their rows kept for approval, and the previous dataset stays served.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenChargersDropBeyondTheGuard_ShouldRejectAndServeThePrevious()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRegionAsync();
		_ = upstream.Forget("chargers").Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("A")));

		var result = await host.RunRegionAsync();

		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.GuardRejected");
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Status\" = 'Rejected' AND \"Source\" = 'Chargers'")).Should().Be(1);
		(await host.CountAsync("SELECT \"RowCount\" FROM published_datasets WHERE \"Source\" = 'Chargers'")).Should().Be(4);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(5);
	}
	#endregion

	#region Atomicity Tests
	/// <summary>
	/// Verifies that when the outbox insert of a publication fails, the whole publication is undone: no snapshot, no rows, no step, and the published dataset is unchanged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Publish_WhenTheOutboxInsertFails_ShouldLeaveNothingVisible()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRegionAsync();
		await host.Harness.ExecuteAsync("CREATE FUNCTION fail_outbox() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'the outbox is down'; END $$");
		await host.Harness.ExecuteAsync("CREATE TRIGGER fail_outbox BEFORE INSERT ON \"OutboxMessages\" FOR EACH ROW WHEN (NEW.\"EventType\" LIKE '%DatasetPublished%') EXECUTE FUNCTION fail_outbox()");
		_ = upstream.Forget("chargers").Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("E"), UpstreamFixtures.Charger("F"))).Page("chargers", 2, UpstreamFixtures.Collection(UpstreamFixtures.Charger("G"), UpstreamFixtures.Charger("H"))).Page("chargers", 4, UpstreamFixtures.Collection());

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(5);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(4);
		(await host.CountAsync("SELECT count(*) FROM source_fetches WHERE \"Outcome\" = 'Published'")).Should().Be(5);
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'Chargers' AND \"RowCount\" = 4")).Should().Be(1);
	}
	#endregion

	#region Isolation Tests
	/// <summary>
	/// Verifies that while a download is staging, a reader on another connection never sees a half-copied snapshot: it counts the old rows, then the old and the new ones.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Publish_WhileStaging_ShouldServeThePreviousSnapshot()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRegionAsync();
		_ = upstream.Forget("chargers").Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("X"), UpstreamFixtures.Charger("Y"))).Page("chargers", 2, UpstreamFixtures.Collection(UpstreamFixtures.Charger("Z"), UpstreamFixtures.Charger("W"))).Page("chargers", 4, UpstreamFixtures.Collection());
		upstream.Pause = TimeSpan.FromMilliseconds(100);

		var running = host.RunRegionAsync();
		var seen = new HashSet<long>();
		while (!running.IsCompleted)
		{
			_ = seen.Add(await host.CountAsync("SELECT count(*) FROM charging_points"));
			await Task.Delay(TimeSpan.FromMilliseconds(30));
		}

		_ = await running;
		seen.Should().BeSubsetOf([4L, 8L]);
		(await host.CountAsync("SELECT count(*) FROM charging_points")).Should().Be(8);
	}
	#endregion
}
