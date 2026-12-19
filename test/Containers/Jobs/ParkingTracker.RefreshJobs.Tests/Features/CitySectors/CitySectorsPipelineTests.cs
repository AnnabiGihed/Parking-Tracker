using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.FinishRefreshRun;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.RefreshJobs.Features.CitySectors;
using ParkingTracker.RefreshJobs.Features.Refresh.Downloads;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the City sector builder job (ADR-0043 step 11) through the real host, the recorded City documents and a real
///              database under the rights of <c>pt_jobs</c>: documents that did not change leave the published sectors alone and are not
///              parsed, a document that changed is read and replaces its sector, and a document that is unreadable, lists far fewer
///              streets, is not a PDF or cannot be fetched fails the source and leaves the published sectors in place.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CitySectorsPipelineTests
{
	#region Constants
	/// <summary>
	/// The query that counts the snapshots of the City sectors, the seed included.
	/// </summary>
	private const string SnapshotCount = "SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'CitySectors'";

	/// <summary>
	/// The file of the document of Bois de la Cambre, the smallest sector.
	/// </summary>
	private const string SmallSectorFile = "BOIS%20DE%20LA%20CAMBRE.pdf";

	/// <summary>
	/// The file of the document of the Pentagone, the largest sector.
	/// </summary>
	private const string LargeSectorFile = "PENTAGONE.pdf";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CitySectorsPipelineTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CitySectorsPipelineTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that documents that did not change leave the sectors as they are: the run verifies the dataset unchanged, publishes no
	/// new snapshot and reads each of the ten street lists once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithTheDocumentsOfTheSeed_ShouldVerifyTheSectorsUnchanged()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded, Failures(result.Value));
		(await host.CountAsync(SnapshotCount)).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM source_fetches WHERE \"Outcome\" = 'Unchanged'")).Should().Be(1);
		upstream.Requested.Select(address => address.AbsoluteUri).Should().BeEquivalentTo(TodaysCityDocuments.StreetListUrls.Select(url => new Uri(url).AbsoluteUri));
	}

	/// <summary>
	/// Verifies that a document that changed is read: its sector is replaced by the streets of the new document with the new
	/// fingerprint, the other sectors stay, and the snapshot is a new one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentChanged_ShouldReplaceItsSectorWithTheStreetsOfTheNewDocument()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		_ = upstream.DocumentBytes(SmallSectorFile, RecordedCityDocuments.Read(Address(LargeSectorFile)));
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded, Failures(result.Value));
		(await host.CountAsync(SnapshotCount)).Should().Be(2);
		(await host.CountAsync(StreetsOfPublished("bois-cambre"))).Should().Be(403);
		(await host.CountAsync(StreetsOfPublished("louise"))).Should().Be(49);
		(await host.CountAsync($"SELECT count(*) FROM {PublishedRows("bois-cambre")} AND r.\"Sources\"->0->>'sha256' = '{RecordedCityDocuments.Sha256Of(Address(LargeSectorFile))}'")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that a document that changed but still lists its streets replaces the fingerprint of its sector and keeps the streets,
	/// which is what a City that republished the same list looks like.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentWasRepublishedWithTheSameStreets_ShouldKeepTheStreetsAndTakeTheNewFingerprint()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		var republished = RecordedCityDocuments.Read(Address("LOUISE.pdf")).Concat("\n% republished\n"u8.ToArray()).ToArray();
		_ = upstream.DocumentBytes("LOUISE.pdf", republished);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded, Failures(result.Value));
		(await host.CountAsync(SnapshotCount)).Should().Be(2);
		(await host.CountAsync(StreetsOfPublished("louise"))).Should().Be(49);
		(await host.CountAsync($"SELECT count(*) FROM {PublishedRows("louise")} AND r.\"Sources\"->0->>'sha256' <> '{RecordedCityDocuments.Sha256Of(Address("LOUISE.pdf"))}'")).Should().Be(1);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a document with far fewer streets than the published sector fails the source with the street count code and keeps
	/// the published sectors, so a misread document never shrinks a sector.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentListsFarFewerStreets_ShouldFailTheSourceAndKeepTheSectors()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		_ = upstream.DocumentBytes(LargeSectorFile, RecordedCityDocuments.Read(Address("NORD_2.pdf")));
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.CitySectorStreetsDropped");
		await AssertSeedKeptAsync(host, "pentagone", 403);
	}

	/// <summary>
	/// Verifies that a PDF that cannot be read as text fails the source with its own code and keeps the published sectors.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentCannotBeRead_ShouldFailTheSourceAndKeepTheSectors()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		_ = upstream.Document("LOUISE.pdf", "%PDF-1.7 this is not a document");
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(code => code.Value).Should().Equal("Refresh.CitySectorUnreadable");
		await AssertSeedKeptAsync(host, "louise", 49);
	}

	/// <summary>
	/// Verifies that a page of the site in place of a document fails the source and keeps the published sectors.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenADocumentIsNotAPdf_ShouldFailTheSourceAndKeepTheSectors()
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs();
		_ = upstream.Document("LOUISE.pdf", "<html>Page not found</html>");
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(code => code.Value).Should().Equal("City.BadResponse");
		await AssertSeedKeptAsync(host, "louise", 49);
	}

	/// <summary>
	/// Verifies that a document the service answers with a failure status fails the source with the matching code and keeps the sectors.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="code">The failure code the source is expected to record.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.NotFound, "City.Refused")]
	[InlineData(HttpStatusCode.ServiceUnavailable, "City.Unavailable")]
	public async Task Run_WhenADocumentAnswersAFailureStatus_ShouldFailTheSourceAndKeepTheSectors(HttpStatusCode status, string code)
	{
		var upstream = new RecordedUpstreamHandler().WithRecordedCityPdfs().DocumentStatus("HAREN.pdf", status);
		await using var host = await PipelineHost.StartAsync(server, upstream);

		var result = await host.RunCitySectorsAsync();

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Select(failure => failure.Value).Should().Equal(code);
		await AssertSeedKeptAsync(host, "haren", 62);
	}
	#endregion

	#region Wiring Tests
	/// <summary>
	/// Verifies that the catalogue serves the City sectors job of the region only.
	/// </summary>
	[Fact]
	public void Find_ShouldServeTheCitySectorsJobOfTheRegionOnly()
	{
		RecurringJobCatalog.Find("region", RefreshJob.CitySectors)!.Id.Should().Be("refresh:city-sectors");
		RecurringJobCatalog.Find("bruxelles", RefreshJob.CitySectors).Should().BeNull();
		RecurringJobCatalog.Find("ixelles", RefreshJob.CitySectors).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the City sectors are rebuilt for the region only, and that the download of the region is the one of the builder.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Create_CitySectors_ShouldBeForTheRegionOnly()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		var downloads = host.Services.GetRequiredService<SourceDownloads>();

		var bruxelles = () => downloads.CreateAsync("bruxelles", SourceKind.CitySectors, CancellationToken.None);

		_ = await bruxelles.Should().ThrowAsync<ArgumentOutOfRangeException>();
		(await downloads.CreateAsync("region", SourceKind.CitySectors, CancellationToken.None)).Should().BeOfType<CitySectorsDownload>();
	}

	/// <summary>
	/// Verifies that the builder refuses to run, instead of rebuilding nothing, when the City sectors are not published.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadAsync_WithoutPublishedCitySectors_ShouldThrow()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		await host.Harness.ExecuteAsync("DELETE FROM published_datasets WHERE \"Source\" = 'CitySectors'");

		var read = () => host.Services.GetRequiredService<PublishedCitySectors>().ReadAsync(CancellationToken.None);

		_ = await read.Should().ThrowAsync<InvalidOperationException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gets the address of a document of the City.
	/// </summary>
	/// <param name="file">The file name, as it is in the address.</param>
	/// <returns>The address.</returns>
	private static string Address(string file) => "https://www.bruxelles.be/sites/default/files/bxl/" + file;

	/// <summary>
	/// Writes the failure codes of a run, for the message of an assertion.
	/// </summary>
	/// <param name="run">The finished run.</param>
	/// <returns>The codes, separated by commas.</returns>
	private static string Failures(FinishedRun run) => string.Join(",", run.StepFailures.Select(code => code.Value));

	/// <summary>
	/// Writes the part of a query that selects the row of a sector in the published snapshot of the City sectors.
	/// </summary>
	/// <param name="sectorId">The identifier of the sector.</param>
	/// <returns>The table with its join and the first condition, to which a query adds <c>AND</c> conditions.</returns>
	private static string PublishedRows(string sectorId)
	{
		return $"reference_city_sectors r JOIN published_datasets p ON p.\"SnapshotId\" = r.\"SnapshotId\" WHERE p.\"Source\" = 'CitySectors' AND r.\"SectorId\" = '{sectorId}'";
	}

	/// <summary>
	/// Writes the query that reads the number of streets of a sector in the published snapshot.
	/// </summary>
	/// <param name="sectorId">The identifier of the sector.</param>
	/// <returns>The query.</returns>
	private static string StreetsOfPublished(string sectorId)
	{
		return $"SELECT jsonb_array_length(r.\"Streets\") FROM {PublishedRows(sectorId)}";
	}

	/// <summary>
	/// Checks that the seed is the only snapshot of the City sectors and a sector still holds its streets.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="sectorId">The identifier of the sector.</param>
	/// <param name="streets">The number of streets the sector has in the seed.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	private static async Task AssertSeedKeptAsync(PipelineHost host, string sectorId, int streets)
	{
		(await host.CountAsync(SnapshotCount).ConfigureAwait(false)).Should().Be(1);
		(await host.CountAsync(StreetsOfPublished(sectorId)).ConfigureAwait(false)).Should().Be(streets);
	}
	#endregion
}
