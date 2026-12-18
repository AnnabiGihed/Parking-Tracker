using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the City documents check (architecture 5.6) through the real host, the recorded upstream and a real database
///              under the rights of <c>pt_jobs</c>: the ten documents are published as fingerprints, an unchanged rerun publishes
///              nothing new, a changed document replaces the dataset and raises the official-list event, and a document that cannot be
///              read or is not a PDF fails the source and leaves the previous dataset published.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CityDocumentsCheckPipelineTests
{
	#region Constants
	/// <summary>
	/// The query that counts the datasets published for the City documents.
	/// </summary>
	private const string PublishedCount = "SELECT count(*) FROM published_datasets WHERE \"Source\" = 'CityDocuments'";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentsCheckPipelineTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CityDocumentsCheckPipelineTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that a run publishes the fingerprints of the ten documents with their headers, hash and size.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithTheRecordedDocuments_ShouldPublishTenFingerprints()
	{
		var upstream = new RecordedUpstreamHandler().WithDocuments();
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCityDocumentsAsync();

		result.IsSuccess.Should().BeTrue();
		result.Value.Status.Should().Be(RunStatus.Succeeded, $"{result.Value.FailureCode?.Value}|{string.Join(",", result.Value.StepFailures.Select(code => code.Value))}");
		(await host.CountAsync(PublishedCount)).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM official_documents")).Should().Be(10);
		(await host.CountAsync("SELECT count(DISTINCT \"Url\") FROM official_documents WHERE \"ETag\" LIKE '\"tag-%' AND \"LastModified\" IS NOT NULL AND length(\"Sha256\") = 64 AND \"Length\" = 17")).Should().Be(10);
		upstream.Requested.Select(address => address.AbsoluteUri).Should().Equal(TodaysCityDocuments.Urls.Select(url => new Uri(url).AbsoluteUri));
	}

	/// <summary>
	/// Verifies that a second run with the same documents verifies the dataset unchanged and stores no new rows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_Twice_WithTheSameDocuments_ShouldPublishNothingNew()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithDocuments());
		_ = await host.RunCityDocumentsAsync();

		var second = await host.RunCityDocumentsAsync();

		second.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes')")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM official_documents")).Should().Be(10);
		(await host.CountAsync("SELECT count(*) FROM source_fetches WHERE \"Outcome\" = 'Unchanged'")).Should().Be(1);
		(await host.OutboxAsync("OfficialListChanged")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a document that changed replaces the dataset and raises the official-list event.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentChanged_ShouldRepublishAndRaiseTheOfficialListEvent()
	{
		var upstream = new RecordedUpstreamHandler().WithDocuments();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunCityDocumentsAsync();
		_ = upstream.Document(new Uri(TodaysCityDocuments.Urls[0]).Segments[^1], "%PDF-1.7 revised by the City");

		var second = await host.RunCityDocumentsAsync();

		second.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes')")).Should().Be(2);
		(await host.CountAsync("SELECT count(DISTINCT \"Sha256\") FROM official_documents")).Should().Be(2);
		(await host.OutboxAsync("OfficialListChanged")).Should().Be(1);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a body that is not a PDF fails the source and stores nothing, and that the previous dataset stays published.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentIsNotAPdf_ShouldFailTheSourceAndKeepThePreviousDataset()
	{
		var upstream = new RecordedUpstreamHandler().WithDocuments();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunCityDocumentsAsync();
		_ = upstream.Document(new Uri(TodaysCityDocuments.Urls[3]).Segments[^1], "<html>Page not found</html>");

		var second = await host.RunCityDocumentsAsync();

		second.Value.Status.Should().Be(RunStatus.Failed);
		await AssertPreviousDatasetKeptAsync(host);
	}

	/// <summary>
	/// Verifies that a document larger than the response size limit fails the source with <c>Refresh.ResponseTooLarge</c> and keeps the previous dataset.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentIsOverTheSizeLimit_ShouldFailWithResponseTooLargeAndKeepThePreviousDataset()
	{
		var upstream = new RecordedUpstreamHandler().WithDocuments();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunCityDocumentsAsync();
		_ = upstream.Document(new Uri(TodaysCityDocuments.Urls[2]).Segments[^1], "%PDF-1.7 " + new string('x', 1_048_576));

		var second = await host.RunCityDocumentsAsync();

		second.Value.Status.Should().Be(RunStatus.Failed);
		second.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.ResponseTooLarge");
		(await host.CountAsync("SELECT count(*) FROM published_datasets WHERE \"LastFailureCode\" = 'Refresh.ResponseTooLarge'")).Should().Be(1);
		await AssertPreviousDatasetKeptAsync(host);
	}

	/// <summary>
	/// Verifies that a document the service answers with a status that is not a success fails the source with the matching code and keeps the previous dataset.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="code">The failure code the source is expected to record.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.NotFound, "City.Refused")]
	[InlineData(HttpStatusCode.InternalServerError, "City.Unavailable")]
	[InlineData(HttpStatusCode.ServiceUnavailable, "City.Unavailable")]
	[InlineData(HttpStatusCode.TooManyRequests, "City.Unavailable")]
	public async Task Run_WhenADocumentAnswersAFailureStatus_ShouldFailTheSourceAndKeepThePreviousDataset(HttpStatusCode status, string code)
	{
		var upstream = new RecordedUpstreamHandler().WithDocuments();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunCityDocumentsAsync();
		_ = upstream.DocumentStatus(new Uri(TodaysCityDocuments.Urls[^1]).Segments[^1], status);

		var second = await host.RunCityDocumentsAsync();

		second.Value.Status.Should().Be(RunStatus.Failed);
		second.Value.StepFailures.Select(failure => failure.Value).Should().Equal(code);
		(await host.CountAsync($"SELECT count(*) FROM published_datasets WHERE \"LastFailureCode\" = '{code}'")).Should().Be(1);
		await AssertPreviousDatasetKeptAsync(host);
	}

	/// <summary>
	/// Verifies that the first run, when a document is missing, publishes nothing at all.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentIsMissingOnTheFirstRun_ShouldPublishNothing()
	{
		var upstream = new RecordedUpstreamHandler().WithDocuments().DocumentStatus(new Uri(TodaysCityDocuments.Urls[5]).Segments[^1], HttpStatusCode.NotFound);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCityDocumentsAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		(await host.CountAsync(PublishedCount)).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM official_documents")).Should().Be(0);
	}
	#endregion

	#region Wiring Tests
	/// <summary>
	/// Verifies that the document list the check reads from the seeded City sectors is today's list: the same ten documents, once each,
	/// in address order.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadUrlsAsync_FromTheSeededCitySectors_ShouldBeTodaysTenDocumentsInOrder()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());

		var urls = await host.Services.GetRequiredService<CityDocumentSources>().ReadUrlsAsync(CancellationToken.None);

		urls.Should().Equal(TodaysCityDocuments.Urls);
		urls.Should().OnlyHaveUniqueItems().And.BeInAscendingOrder(StringComparer.Ordinal);
	}

	/// <summary>
	/// Verifies that the check refuses to run, instead of checking no document, when the City sectors are not published.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadUrlsAsync_WithoutPublishedCitySectors_ShouldThrow()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		await host.Harness.ExecuteAsync("DELETE FROM published_datasets WHERE \"Source\" = 'CitySectors'");

		var read = () => host.Services.GetRequiredService<CityDocumentSources>().ReadUrlsAsync(CancellationToken.None);

		_ = await read.Should().ThrowAsync<InvalidOperationException>();
	}

	/// <summary>
	/// Verifies that the catalogue serves the City documents job of the City of Brussels only.
	/// </summary>
	[Fact]
	public void Find_ShouldServeTheCityDocumentsCheckOfTheCityOnly()
	{
		RecurringJobCatalog.Find("bruxelles", RefreshJob.CityDocuments)!.Id.Should().Be("check:city-documents");
		RecurringJobCatalog.Find("region", RefreshJob.CityDocuments).Should().BeNull();
		RecurringJobCatalog.Find("ixelles", RefreshJob.CityDocuments).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the City documents are refused for any area but the City of Brussels.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Create_CityDocumentsForAnotherArea_ShouldThrow()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		var downloads = host.Services.GetRequiredService<SourceDownloads>();

		var region = () => downloads.CreateAsync("region", SourceKind.CityDocuments, CancellationToken.None);

		_ = await region.Should().ThrowAsync<ArgumentOutOfRangeException>();
		(await downloads.CreateAsync("bruxelles", SourceKind.CityDocuments, CancellationToken.None)).Source.Should().Be(SourceKind.CityDocuments);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks that the first dataset is the only snapshot and is still the one published.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	private static async Task AssertPreviousDatasetKeptAsync(PipelineHost host)
	{
		(await host.CountAsync(PublishedCount).ConfigureAwait(false)).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" NOT IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes')").ConfigureAwait(false)).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM official_documents").ConfigureAwait(false)).Should().Be(10);
		(await host.CountAsync("SELECT count(DISTINCT \"Sha256\") FROM official_documents").ConfigureAwait(false)).Should().Be(1);
		(await host.OutboxAsync("OfficialListChanged").ConfigureAwait(false)).Should().Be(0);
	}
	#endregion
}
