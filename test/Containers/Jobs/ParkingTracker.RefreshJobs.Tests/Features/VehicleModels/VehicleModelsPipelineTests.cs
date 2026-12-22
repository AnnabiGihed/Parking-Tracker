using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using ParkingTracker.RefreshJobs.Features.Upstream;
using ParkingTracker.RefreshJobs.Features.VehicleModels;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.VehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the car models refresh (ADR-0048) through the real host, a recorded answer of the RDW register and a real
///              database under the rights of <c>pt_jobs</c>: the models of the published makes are published as the region's car
///              models, an equal answer leaves them alone, the application token is sent only when it is configured, and an answer
///              that is refused, unavailable, malformed, cut at the row limit or empty publishes nothing and keeps the models served.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class VehicleModelsPipelineTests
{
	#region Constants
	/// <summary>
	/// The query that counts the snapshots of the car models.
	/// </summary>
	private const string SnapshotCount = "SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'VehicleModels'";

	/// <summary>
	/// The recorded answer: a Tesla model in two spellings, two Dacia models, a model of a make that is not curated and a row without a count.
	/// </summary>
	private const string Answer = "[" +
		"{\"merk\":\"DACIA\",\"handelsbenaming\":\"SANDERO\",\"n\":\"31096\",\"first\":\"20080625\",\"last\":\"20261219\"}," +
		"{\"merk\":\"DACIA\",\"handelsbenaming\":\"DUSTER\",\"n\":\"19719\",\"first\":\"20100407\",\"last\":\"20261219\"}," +
		"{\"merk\":\"HYMER\",\"handelsbenaming\":\"B 514\",\"n\":\"214\",\"first\":\"20031009\",\"last\":\"20150522\"}," +
		"{\"merk\":\"TESLA\",\"handelsbenaming\":\"Model Y\",\"n\":\"692\",\"first\":\"20210823\",\"last\":\"20250902\"}," +
		"{\"merk\":\"TESLA\",\"handelsbenaming\":\"MODEL Y\",\"n\":\"62754\",\"first\":\"20200630\",\"last\":\"20261219\"}," +
		"{\"merk\":\"TESLA\",\"handelsbenaming\":\"MODEL 3\"}]";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleModelsPipelineTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public VehicleModelsPipelineTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that the models of the curated makes are published with the merged spellings, the make that is not curated is left
	/// out, and the request is the one aggregate request of the plan.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithTheRecordedAnswer_ShouldPublishTheModelsOfTheCuratedMakes()
	{
		var upstream = new RecordedUpstreamHandler().WithVehicleModels(Answer);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunVehicleModelsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded, string.Join(",", result.Value.StepFailures.Select(code => code.Value)));
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'VehicleModels'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM reference_vehicle_models")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM reference_vehicle_models WHERE \"MakeCode\" = 'tesla' AND \"Name\" = 'MODEL Y' AND \"Registrations\" = 63446 AND \"FirstYear\" = 2020 AND \"LastYear\" = 2026")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM reference_vehicle_models WHERE \"MakeCode\" = 'dacia'")).Should().Be(2);
		upstream.Requested.Should().ContainSingle().Which.Host.Should().Be("opendata.rdw.nl");
		upstream.Requested[0].AbsolutePath.Should().Be("/resource/m9d7-ebf2.json");
		(await host.OutboxAsync("DatasetPublished")).Should().Be(5, "the car models and the four reference sets the start seeded");
	}

	/// <summary>
	/// Verifies that an equal answer a month later leaves the models as they are: no new snapshot, the fetch recorded as unchanged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithAnEqualAnswerTwice_ShouldKeepTheFirstSnapshot()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithVehicleModels(Answer));
		_ = await host.RunVehicleModelsAsync();

		var result = await host.RunVehicleModelsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync(SnapshotCount)).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM source_fetches WHERE \"Outcome\" = 'Unchanged'")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that a changed answer publishes a new snapshot that replaces the served models.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithAChangedAnswer_ShouldPublishANewSnapshot()
	{
		var upstream = new RecordedUpstreamHandler().WithVehicleModels(Answer);
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunVehicleModelsAsync();
		_ = upstream.Forget("models").WithVehicleModels(Answer.Replace("\"31096\"", "\"31200\"", StringComparison.Ordinal));

		var result = await host.RunVehicleModelsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync(SnapshotCount)).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM published_datasets p JOIN reference_vehicle_models m ON m.\"SnapshotId\" = p.\"SnapshotId\" WHERE p.\"Source\" = 'VehicleModels'")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM reference_vehicle_models m JOIN published_datasets p ON m.\"SnapshotId\" = p.\"SnapshotId\" WHERE p.\"Source\" = 'VehicleModels' AND m.\"Registrations\" = 31200")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that no token header is sent when none is configured, and that the configured one is sent in <c>X-App-Token</c>.
	/// </summary>
	/// <param name="token">The configured token, empty for none.</param>
	/// <param name="expected">The header the request is expected to carry, or <see langword="null"/> for none.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("", null)]
	[InlineData("   ", null)]
	[InlineData("token-of-the-test", "token-of-the-test")]
	[InlineData("  padded-token ", "padded-token")]
	public async Task Run_ShouldSendTheApplicationTokenOnlyWhenConfigured(string token, string? expected)
	{
		var upstream = new RecordedUpstreamHandler().WithVehicleModels(Answer);
		await using var host = await PipelineHost.StartAsync(server, upstream, configure: services => services.PostConfigure<RefreshJobsOptions>(options => options.Rdw.AppToken = token));

		_ = await host.RunVehicleModelsAsync();

		upstream.AppTokens.Should().Equal(expected);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a service that answers a failure status fails the source with the matching code, publishes nothing and, for the
	/// codes that a retry may cure, is transient.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="code">The failure code the source is expected to record.</param>
	/// <param name="transient">Whether the failure is worth a retry.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.ServiceUnavailable, "Rdw.Unavailable", true)]
	[InlineData(HttpStatusCode.InternalServerError, "Rdw.Unavailable", true)]
	[InlineData(HttpStatusCode.NotFound, "Rdw.Refused", false)]
	[InlineData(HttpStatusCode.Forbidden, "Rdw.Refused", false)]
	public async Task Run_WhenTheServiceAnswersAFailureStatus_ShouldFailTheSourceAndPublishNothing(HttpStatusCode status, string code, bool transient)
	{
		var upstream = new RecordedUpstreamHandler().Status("models", 0, status);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunVehicleModelsAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(failure => failure.Value).Should().Equal(code);
		result.Value.StepFailures.Should().OnlyContain(failure => TransientFailures.IsTransient(failure) == transient);
		await AssertNothingPublishedAsync(host);
	}

	/// <summary>
	/// Verifies that a service that does not answer in time fails the source with the timeout code, which is transient.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheServiceDoesNotAnswerInTime_ShouldFailWithATransientTimeout()
	{
		var upstream = new RecordedUpstreamHandler().Silence("models", 0);
		await using var host = await PipelineHost.StartAsync(server, upstream, configure: services => services.PostConfigure<RefreshJobsOptions>(options => options.Rdw.Timeout = TimeSpan.FromSeconds(10)));

		var result = await host.RunVehicleModelsAsync();

		result.Value.StepFailures.Select(failure => failure.Value).Should().Equal("Rdw.Timeout");
		result.Value.StepFailures.Should().OnlyContain(failure => TransientFailures.IsTransient(failure));
		await AssertNothingPublishedAsync(host);
	}

	/// <summary>
	/// Verifies that an answer that is not an array of rows fails the source with the bad response code, which is not transient.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheAnswerIsNotAnArray_ShouldFailWithABadResponse()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithVehicleModels("{\"error\":true,\"message\":\"query.soql.no-such-column\"}"));

		var result = await host.RunVehicleModelsAsync();

		result.Value.StepFailures.Select(failure => failure.Value).Should().Equal("Rdw.BadResponse");
		result.Value.StepFailures.Should().OnlyContain(failure => !TransientFailures.IsTransient(failure));
		await AssertNothingPublishedAsync(host);
	}

	/// <summary>
	/// Verifies that an answer as long as the limit of the request is refused, because the register may hold more rows than it sent,
	/// and that the failure is not transient.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheAnswerReachesTheRowLimit_ShouldFailAndPublishNothing()
	{
		var rows = Enumerable.Range(0, 50_000).Select(index => $"{{\"merk\":\"DACIA\",\"handelsbenaming\":\"M{index}\",\"n\":\"50\"}}");
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithVehicleModels($"[{string.Join(',', rows)}]"), configure: services => services.PostConfigure<RefreshJobsOptions>(options => options.Upstream.MaxResponseBytes = 8_388_608));

		var result = await host.RunVehicleModelsAsync();

		result.Value.StepFailures.Select(failure => failure.Value).Should().Equal("Rdw.LimitReached");
		result.Value.StepFailures.Should().OnlyContain(failure => !TransientFailures.IsTransient(failure));
		await AssertNothingPublishedAsync(host);
	}

	/// <summary>
	/// Verifies that an answer with no usable model, such as rows of makes that are not curated, is refused by the guard and the
	/// models published before stay served.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenNoModelIsLeft_ShouldBeRefusedAndKeepThePublishedModels()
	{
		var upstream = new RecordedUpstreamHandler().WithVehicleModels(Answer);
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunVehicleModelsAsync();
		_ = upstream.Forget("models").WithVehicleModels("[{\"merk\":\"HYMER\",\"handelsbenaming\":\"B 514\",\"n\":\"214\"}]");

		var result = await host.RunVehicleModelsAsync();

		result.Value.StepFailures.Select(failure => failure.Value).Should().Equal("Refresh.GuardRejected");
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'VehicleModels' AND \"Status\" = 'Rejected'")).Should().Be(1);
		(await host.CountAsync("SELECT \"RowCount\" FROM published_datasets WHERE \"Source\" = 'VehicleModels'")).Should().Be(3);
	}

	/// <summary>
	/// Verifies that the run refuses to start, instead of dropping every model, when no makes are published.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_WithoutPublishedMakes_ShouldThrow()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		await host.Harness.ExecuteAsync("DELETE FROM published_datasets WHERE \"Source\" = 'VehicleMakes'");

		var read = () => host.Services.GetRequiredService<PublishedVehicleMakes>().ReadAsync(CancellationToken.None);

		_ = await read.Should().ThrowAsync<InvalidOperationException>();
	}
	#endregion

	#region Wiring Tests
	/// <summary>
	/// Verifies that the catalogue serves the car models job of the region only, once a month.
	/// </summary>
	[Fact]
	public void Find_ShouldServeTheCarModelsJobOfTheRegionOnly()
	{
		RecurringJobCatalog.Find("region", RefreshJob.VehicleModels)!.Id.Should().Be("refresh:vehicle-models");
		RecurringJobCatalog.Find("bruxelles", RefreshJob.VehicleModels).Should().BeNull();
		RecurringJobCatalog.Find("ixelles", RefreshJob.VehicleModels).Should().BeNull();
		VehicleModelsRefreshJob.RecurringJobId.Should().Be("refresh:vehicle-models");
	}

	/// <summary>
	/// Verifies that the car models are downloaded for the region only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Create_VehicleModels_ShouldBeForTheRegionOnly()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		var downloads = host.Services.GetRequiredService<SourceDownloads>();

		var bruxelles = () => downloads.CreateAsync("bruxelles", SourceKind.VehicleModels, CancellationToken.None);

		_ = await bruxelles.Should().ThrowAsync<ArgumentOutOfRangeException>();
		(await downloads.CreateAsync("region", SourceKind.VehicleModels, CancellationToken.None)).Should().BeOfType<VehicleModelsDownload>();
	}

	/// <summary>
	/// Verifies the defaults of the register settings: no token, a two-minute limit and the first run at start-up.
	/// </summary>
	[Fact]
	public void RdwSettings_ByDefault_ShouldHaveNoTokenAndATwoMinuteLimit()
	{
		var settings = new RefreshJobsOptions().Rdw;

		settings.AppToken.Should().BeEmpty();
		settings.Timeout.Should().Be(TimeSpan.FromSeconds(120));
		settings.QueueFirstRun.Should().BeTrue();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Asserts that a failed run left no car models published, no row stored and no snapshot published.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	private static async Task AssertNothingPublishedAsync(PipelineHost host)
	{
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'VehicleModels'").ConfigureAwait(false)).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM reference_vehicle_models").ConfigureAwait(false)).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'VehicleModels' AND \"Status\" = 'Published'").ConfigureAwait(false)).Should().Be(0);
	}
	#endregion
}
