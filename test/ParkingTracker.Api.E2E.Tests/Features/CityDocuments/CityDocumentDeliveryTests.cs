using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;
using ParkingTracker.Backend.Application.Features.CityDocuments.Models;
using ParkingTracker.Contracts.Features.CityDocuments;
using ParkingTracker.Contracts.Features.ClientConfig;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The delivery of the City documents at the API (ADR-0053): when client-config asks for them, who may send them, what is
///              refused, and that the complete delivery asks once for the rebuild of the City sectors.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CityDocumentDeliveryTests
{
	#region Constants
	/// <summary>
	/// The client configuration.
	/// </summary>
	private const string ConfigRoute = "/api/v1/client-config";

	/// <summary>
	/// The delivery of one document.
	/// </summary>
	private const string UploadRoute = "/api/v1/city-documents?url=";

	/// <summary>
	/// The account on the admin allow-list.
	/// </summary>
	private const string OwnerSubject = "google-owner-1";

	/// <summary>
	/// An account outside it.
	/// </summary>
	private const string DriverSubject = "google-driver-1";

	/// <summary>
	/// The documents of the seeded sectors.
	/// </summary>
	private const int ExpectedDocuments = 11;

	/// <summary>
	/// Counts the requests for a refresh in the outbox.
	/// </summary>
	private const string RebuildRequests = "SELECT count(*)::int AS \"Value\" FROM \"OutboxMessages\" WHERE \"EventType\" LIKE '%RefreshRequestedDomainEvent%'";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentDeliveryTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CityDocumentDeliveryTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Asking Tests
	/// <summary>
	/// Verifies that nothing is asked, and the property is left out, while nothing failed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_WithoutAFailure_ShouldLeaveOutTheList()
	{
		await using var harness = await StartAsync();
		var owner = await harness.SignInAsync(OwnerSubject);

		var answer = await SendAsync(harness, HttpMethod.Get, ConfigRoute, owner.AccessToken);

		(await answer.Content.ReadAsStringAsync()).Should().NotContain("cityDocumentsWanted");
	}

	/// <summary>
	/// Verifies that a refused list, or a failure older than the last verification, asks for nothing.
	/// </summary>
	/// <param name="code">The failure code.</param>
	/// <param name="verifiedAfter">Whether the source was verified after the failure.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("Refresh.CitySectorUnreadable", false)]
	[InlineData("Refresh.CitySectorStreetsDropped", false)]
	[InlineData("City.Timeout", true)]
	public async Task GetClientConfig_WhenTheCityWasRead_ShouldAskForNothing(string code, bool verifiedAfter)
	{
		await using var harness = await StartAsync();
		await FailSectorsAsync(harness, code, verifiedAfter);
		var owner = await harness.SignInAsync(OwnerSubject);

		(await WantedAsync(harness, owner.AccessToken)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a failure of the documents check alone asks for them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_WhenOnlyTheDocumentsCheckFailed_ShouldAsk()
	{
		await using var harness = await StartAsync();
		await PublishCityDocumentsAsync(harness);
		await FailAsync(harness, SourceKind.CityDocuments, "City.Unavailable");
		var owner = await harness.SignInAsync(OwnerSubject);

		(await WantedAsync(harness, owner.AccessToken)).Should().HaveCount(ExpectedDocuments);
	}

	/// <summary>
	/// Verifies that an answer that was not a PDF counts as a site that could not be read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_WhenTheCityAnsweredNoPdf_ShouldAsk()
	{
		await using var harness = await StartAsync();
		await FailSectorsAsync(harness, "City.BadResponse");
		var owner = await harness.SignInAsync(OwnerSubject);

		(await WantedAsync(harness, owner.AccessToken)).Should().HaveCount(ExpectedDocuments);
	}

	/// <summary>
	/// Verifies that a refused list is not asked for again, whatever the documents check says, until the rebuild itself cannot read the
	/// site again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_AfterARefusedList_ShouldAskOnlyAfterALaterSiteFailureOfTheRebuild()
	{
		await using var harness = await StartAsync();
		await PublishCityDocumentsAsync(harness);
		await FailSectorsAsync(harness, "Refresh.CitySectorUnreadable");
		await FailAsync(harness, SourceKind.CityDocuments, "City.Timeout");
		var owner = await harness.SignInAsync(OwnerSubject);
		var afterTheRefusal = await WantedAsync(harness, owner.AccessToken);

		await FailSectorsAsync(harness, "City.Timeout");

		afterTheRefusal.Should().BeNull();
		(await WantedAsync(harness, owner.AccessToken)).Should().HaveCount(ExpectedDocuments);
	}

	/// <summary>
	/// Verifies that only the allow-listed account is asked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_WhenTheSiteWasUnreadable_ShouldAskOnlyTheAllowListedAccount()
	{
		await using var harness = await StartAsync();
		await FailSectorsAsync(harness, "City.Timeout");
		var owner = await harness.SignInAsync(OwnerSubject);
		var driver = await harness.SignInAsync(DriverSubject);

		(await WantedAsync(harness, owner.AccessToken)).Should().HaveCount(ExpectedDocuments);
		(await WantedAsync(harness, driver.AccessToken)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that client-config still answers when the lookup of the documents fails.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_WhenTheLookupFails_ShouldAnswerWithoutTheList()
	{
		await using var harness = await StartAsync(services => services.Replace(ServiceDescriptor.Scoped<ICityDocumentUploads, FailingUploads>()));
		await FailSectorsAsync(harness, "City.Timeout");
		var owner = await harness.SignInAsync(OwnerSubject);

		var answer = await SendAsync(harness, HttpMethod.Get, ConfigRoute, owner.AccessToken);

		answer.StatusCode.Should().Be(HttpStatusCode.OK);
		(await answer.Content.ReadAsStringAsync()).Should().NotContain("cityDocumentsWanted");
	}
	#endregion

	#region Sending Tests
	/// <summary>
	/// Verifies that a partial delivery resumes, that the complete one asks once for the rebuild, and that a repeat asks for nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PutCityDocument_UntilComplete_ShouldResumeAndAskOnceForTheRebuild()
	{
		await using var harness = await StartAsync();
		await FailSectorsAsync(harness, "City.Unavailable");
		var owner = await harness.SignInAsync(OwnerSubject);
		var wanted = (await WantedAsync(harness, owner.AccessToken))!;

		(await PutAsync(harness, wanted[0], owner.AccessToken)).StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await WantedAsync(harness, owner.AccessToken)).Should().Equal(wanted.Skip(1));
		(await CountAsync(harness, RebuildRequests)).Should().Be(0);

		foreach (var url in wanted.Skip(1))
		{
			(await PutAsync(harness, url, owner.AccessToken)).StatusCode.Should().Be(HttpStatusCode.NoContent);
		}

		(await PutAsync(harness, wanted[^1], owner.AccessToken)).StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await WantedAsync(harness, owner.AccessToken)).Should().BeNull();
		(await CountAsync(harness, "SELECT count(*)::int AS \"Value\" FROM city_document_uploads WHERE length(\"Sha256\") = 64")).Should().Be(ExpectedDocuments);
		(await CountAsync(harness, RebuildRequests)).Should().Be(1);
	}

	/// <summary>
	/// Verifies that documents older than 24 hours are asked for again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_WithAnExpiredDocument_ShouldAskForItAgain()
	{
		await using var harness = await StartAsync();
		await FailSectorsAsync(harness, "City.Refused");
		var owner = await harness.SignInAsync(OwnerSubject);
		var wanted = (await WantedAsync(harness, owner.AccessToken))!;
		_ = await PutAsync(harness, wanted[0], owner.AccessToken);
		await ExecuteAsync(harness, "UPDATE city_document_uploads SET \"ReceivedAtUtc\" = now() - interval '25 hours'");

		(await WantedAsync(harness, owner.AccessToken)).Should().HaveCount(ExpectedDocuments);
	}

	/// <summary>
	/// Verifies who may send: nobody without a session, not an account outside the allow-list, and the allow-listed phone session, which
	/// stays refused by the admin endpoints.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PutCityDocument_ByCaller_ShouldAllowOnlyTheAllowListedAccount()
	{
		await using var harness = await StartAsync();
		await FailSectorsAsync(harness, "City.Timeout");
		var owner = await harness.SignInAsync(OwnerSubject);
		var driver = await harness.SignInAsync(DriverSubject);
		var url = (await WantedAsync(harness, owner.AccessToken))![0];

		(await PutAsync(harness, url, token: null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await PutAsync(harness, url, driver.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
		(await PutAsync(harness, url, owner.AccessToken)).StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/areas", owner.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
	}

	/// <summary>
	/// Verifies the refused requests: an address that is not expected, a body that is not a PDF, one that is too large and another type.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PutCityDocument_WithARefusedRequest_ShouldStoreNothing()
	{
		await using var harness = await StartAsync();
		await FailSectorsAsync(harness, "City.Timeout");
		var owner = await harness.SignInAsync(OwnerSubject);
		var url = (await WantedAsync(harness, owner.AccessToken))![0];

		var unknown = await PutAsync(harness, "https://www.bruxelles.be/other.pdf", owner.AccessToken);
		var notPdf = await PutAsync(harness, url, owner.AccessToken, "<html></html>"u8.ToArray());
		var tooLarge = await PutAsync(harness, url, owner.AccessToken, new byte[CityDocumentContract.MaximumDocumentBytes + 1]);
		var otherType = await PutAsync(harness, url, owner.AccessToken, mediaType: "text/plain");

		unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await unknown.Content.ReadAsStringAsync()).Should().Contain("CityDocument.Address.Unknown");
		notPdf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await notPdf.Content.ReadAsStringAsync()).Should().Contain("CityDocument.Content.NotAPdf");
		tooLarge.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
		otherType.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
		(await CountAsync(harness, "SELECT count(*)::int AS \"Value\" FROM city_document_uploads")).Should().Be(0);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the API with one allow-listed account and the City and tolerance sectors published, as the jobs host seeds them.
	/// </summary>
	/// <param name="configureServices">Changes the services.</param>
	/// <returns>The harness.</returns>
	private async Task<SignInHarness> StartAsync(Action<IServiceCollection>? configureServices = null)
	{
		var harness = await SignInHarness.StartAsync(server, settings: new Dictionary<string, string?>(StringComparer.Ordinal) { ["Admin:Subjects"] = OwnerSubject }, configureServices: configureServices).ConfigureAwait(false);
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.CitySectors, DateTimeOffset.UtcNow, (stager, id) => stager.StageCitySectorsAsync(id, ReferenceSeedReader.ReadCitySectors().ToAsyncEnumerable())).ConfigureAwait(false);
			await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.ToleranceSectors, DateTimeOffset.UtcNow, (stager, id) => stager.StageToleranceSectorsAsync(id, ReferenceSeedReader.ReadToleranceSectors().ToAsyncEnumerable())).ConfigureAwait(false);
		}

		return harness;
	}

	/// <summary>
	/// Records a failure of the City sectors source.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="code">The failure code.</param>
	/// <param name="verifiedAfter">Whether the source was verified after the failure.</param>
	/// <returns>A task that completes when the row changed.</returns>
	private static Task FailSectorsAsync(SignInHarness harness, string code, bool verifiedAfter = false)
	{
		return FailAsync(harness, SourceKind.CitySectors, code, verifiedAfter);
	}

	/// <summary>
	/// Records a failure of one published source.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="source">The source.</param>
	/// <param name="code">The failure code.</param>
	/// <param name="verifiedAfter">Whether the source was verified after the failure.</param>
	/// <returns>A task that completes when the row changed.</returns>
	private static Task FailAsync(SignInHarness harness, SourceKind source, string code, bool verifiedAfter = false)
	{
		var verified = verifiedAfter ? "now()" : "now() - interval '2 hours'";
		return ExecuteAsync(harness, $"UPDATE published_datasets SET \"LastFailureCode\" = '{code}', \"LastFailedAtUtc\" = now() - interval '1 hour', \"VerifiedAtUtc\" = {verified} WHERE \"Source\" = '{source}'");
	}

	/// <summary>
	/// Publishes a documents check of the City, so that it can be marked as failed.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	private static async Task PublishCityDocumentsAsync(SignInHarness harness)
	{
		var document = new SourceFingerprint("https://www.bruxelles.be/sites/default/files/bxl/PENTAGONE.pdf", null, 1, null, new string('0', 64));
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await seeder.PublishAsync(CoverageArea.CityOfBrusselsCode, SourceKind.CityDocuments, DateTimeOffset.UtcNow, (stager, id) => stager.StageOfficialDocumentsAsync(id, new[] { document }.ToAsyncEnumerable())).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Runs a statement as the owner of the database.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="sql">The statement.</param>
	/// <returns>A task that completes when it ran.</returns>
	private static async Task ExecuteAsync(SignInHarness harness, string sql)
	{
		var context = harness.OpenContext();
		await using (context.ConfigureAwait(false))
		{
			_ = await context.Database.ExecuteSqlRawAsync(sql).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Reads one count.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="sql">The query.</param>
	/// <returns>The count.</returns>
	private static async Task<int> CountAsync(SignInHarness harness, string sql)
	{
		var context = harness.OpenContext();
		await using (context.ConfigureAwait(false))
		{
			return (await context.Database.SqlQueryRaw<int>(sql).ToListAsync().ConfigureAwait(false))[0];
		}
	}

	/// <summary>
	/// Sends one request.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The method.</param>
	/// <param name="route">The route.</param>
	/// <param name="token">The access token, or nothing.</param>
	/// <param name="content">The body, or nothing.</param>
	/// <returns>The response.</returns>
	private static async Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string route, string? token, HttpContent? content = null)
	{
		using var request = new HttpRequestMessage(method, route);
		request.Content = content;
		if (token is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		}

		return await harness.Client.SendAsync(request).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the documents client-config asks for.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="token">The access token.</param>
	/// <returns>The addresses, or nothing.</returns>
	private static async Task<IReadOnlyList<string>?> WantedAsync(SignInHarness harness, string token)
	{
		var answer = await SendAsync(harness, HttpMethod.Get, ConfigRoute, token).ConfigureAwait(false);
		answer.EnsureSuccessStatusCode();
		return (await answer.Content.ReadFromJsonAsync<ClientConfigResponse>().ConfigureAwait(false))!.CityDocumentsWanted;
	}

	/// <summary>
	/// Sends one document.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="url">The address of the document.</param>
	/// <param name="token">The access token, or nothing.</param>
	/// <param name="body">The body; a small PDF by default.</param>
	/// <param name="mediaType">The media type of the body.</param>
	/// <returns>The response.</returns>
	private static Task<HttpResponseMessage> PutAsync(SignInHarness harness, string url, string? token, byte[]? body = null, string mediaType = "application/pdf")
	{
		var content = new ByteArrayContent(body ?? "%PDF-1.7 test"u8.ToArray());
		content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
		return SendAsync(harness, HttpMethod.Put, UploadRoute + Uri.EscapeDataString(url), token, content);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A store that always fails, so a test can show that client-config still answers without the list.
	/// </summary>
	private sealed class FailingUploads : ICityDocumentUploads
	{
		#region ICityDocumentUploads Implementation
		/// <inheritdoc />
		public Task<IReadOnlyList<string>> ReadAddressesAsync(DateTimeOffset moment, CancellationToken cancellationToken = default) => throw new InvalidOperationException("The test store fails.");

		/// <inheritdoc />
		public Task<IReadOnlyList<CityDocumentUpload>> ReadAsync(DateTimeOffset moment, CancellationToken cancellationToken = default) => throw new InvalidOperationException("The test store fails.");

		/// <inheritdoc />
		public Task SaveAsync(CityDocumentUpload upload, CancellationToken cancellationToken = default) => throw new InvalidOperationException("The test store fails.");

		/// <inheritdoc />
		public Task DeleteAsync(DateTimeOffset moment, CancellationToken cancellationToken = default) => throw new InvalidOperationException("The test store fails.");
		#endregion
	}
	#endregion
}
