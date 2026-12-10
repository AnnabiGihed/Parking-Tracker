using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using ParkingTracker.Application.Features.AddressSearch.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Features.AddressSearch;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

namespace ParkingTracker.Infrastructure.Tests.Features.AddressSearch;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="PhotonClient"/> and the suggestion request over a stub HTTP handler: the parameters (text, limit,
///              French, the box of Brussels, no position of the user), the reading of a recorded answer with its label and locality
///              without repeated parts, nothing found, the failure codes, and the generic user agent of the registered client.
/// </summary>
public sealed class PhotonClientTests
{
	#region Constants
	/// <summary>
	/// The recorded answer of the service for a search with several results, from the repository root.
	/// </summary>
	private const string SeveralFeaturesFixture = "test/fixtures/photon/suggest-several.json";
	#endregion

	#region Static Instances
	/// <summary>
	/// Timeouts short enough to be reached in a test.
	/// </summary>
	private static readonly SourceTimeouts ShortTimeouts = new(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50));
	#endregion

	#region Request Tests
	/// <summary>
	/// Verifies that the request carries the encoded text, the limit, the French language and the box of Brussels, and nothing else.
	/// </summary>
	[Fact]
	public void Suggestions_Text_ShouldCarryLimitLanguageAndBox()
	{
		PhotonRequests.Suggestions("Rue de la Loi", 5).Should().Be(
			"https://photon.komoot.io/api/?q=Rue%20de%20la%20Loi&limit=5&lang=fr&bbox=4.24,50.76,4.48,50.92");
	}
	#endregion

	#region Parser Tests
	/// <summary>
	/// Verifies the label and the locality of each kind of feature of a recorded answer, and that a feature without a position is left out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Suggest_SeveralFeatures_ShouldBuildLabelAndLocalityWithoutDuplicates()
	{
		var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, await File.ReadAllTextAsync(FixturePath(SeveralFeaturesFixture)));

		var result = await NewClient(handler).SuggestAsync("Loi", 5, CancellationToken.None);

		result.Value.Select(match => (match.Label, match.Locality)).Should().Equal(
			("Rue de la Loi", "1000 Bruxelles"),
			("Rue de la Loi 16", "1040 Etterbeek"),
			("Brasserie de la Loi, Rue de la Loi 20", "1000 Bruxelles"),
			("Parc de Forest", "Forest"));
		result.Value[0].Point.Should().Be(new GeoPoint(50.8467, 4.3525));
		result.Value[1].DisplayName.Should().Be("Rue de la Loi 16, 1040 Etterbeek");
	}

	/// <summary>
	/// Verifies that a street that Photon names twice, as the name and as the street, is written once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Suggest_NameRepeatsTheStreet_ShouldWriteItOnce()
	{
		var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, """{"features":[{"geometry":{"coordinates":[4.35,50.85]},"properties":{"name":"Rue Neuve","street":"rue neuve","housenumber":"5","postcode":"1000","city":"Bruxelles"}}]}""");

		var result = await NewClient(handler).SuggestAsync("Rue", 5, CancellationToken.None);

		result.Value.Should().ContainSingle().Which.Label.Should().Be("rue neuve 5");
	}

	/// <summary>
	/// Verifies that nothing found is an empty success, not a failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Suggest_NothingFound_ShouldSucceedEmpty()
	{
		var result = await NewClient(StubHttpMessageHandler.Always(HttpStatusCode.OK, """{"type":"FeatureCollection","features":[]}""")).SuggestAsync("zzz", 5, CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the request goes to the address built for the text, asking three times the limit so that repeated street
	/// segments still leave a full list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Suggest_Text_ShouldRequestTheBuiltAddress()
	{
		var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, """{"features":[]}""");

		await NewClient(handler).SuggestAsync("Rue Neuve", 3, CancellationToken.None);

		handler.Requests.Should().Equal($"GET {PhotonRequests.Suggestions("Rue Neuve", 9)}");
	}

	/// <summary>
	/// Verifies that the segments of one street, which Photon returns as separate results, are shown once, and that the list
	/// stops at the limit after the repeats are dropped.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Suggest_RepeatedStreetSegments_ShouldShowEachOnceUpToTheLimit()
	{
		const string Segment = """{"geometry":{"coordinates":[4.36,50.83]},"properties":{"name":"Avenue Louise","postcode":"1050","city":"Bruxelles"}}""";
		const string Other = """{"geometry":{"coordinates":[4.41,50.81]},"properties":{"name":"Avenue Louis Dehoux","postcode":"1160","city":"Auderghem"}}""";
		const string Third = """{"geometry":{"coordinates":[4.42,50.84]},"properties":{"name":"Avenue Louis Gribaumont","postcode":"1150","city":"Woluwe-Saint-Pierre"}}""";
		var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, $$"""{"features":[{{Segment}},{{Segment}},{{Other}},{{Segment}},{{Third}}]}""");

		var result = await NewClient(handler).SuggestAsync("Avenue Lou", 2, CancellationToken.None);

		result.Value.Select(match => match.DisplayName).Should().Equal("Avenue Louise, 1050 Bruxelles", "Avenue Louis Dehoux, 1160 Auderghem");
	}

	/// <summary>
	/// Verifies the failures: an answer that is not GeoJSON, text that is not JSON, an HTTP error and a service that does not answer in time.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Suggest_Failures_ShouldGivePhotonCodes()
	{
		var bad = await NewClient(StubHttpMessageHandler.Always(HttpStatusCode.OK, "[]")).SuggestAsync("abc", 5, CancellationToken.None);
		var broken = await NewClient(StubHttpMessageHandler.Always(HttpStatusCode.OK, "<html>")).SuggestAsync("abc", 5, CancellationToken.None);
		var http = await NewClient(StubHttpMessageHandler.Always(HttpStatusCode.TooManyRequests, string.Empty)).SuggestAsync("abc", 5, CancellationToken.None);
		var slow = await new PhotonClient(new HttpClient(StubHttpMessageHandler.Silent()), ShortTimeouts).SuggestAsync("abc", 5, CancellationToken.None);

		bad.Error.Code.Should().Be("Photon.BadResponse");
		broken.Error.Code.Should().Be("Photon.BadResponse");
		http.Error.Message.Should().Be("address suggestions HTTP 429");
		slow.Error.Code.Should().Be("Photon.Timeout");
	}

	/// <summary>
	/// Verifies that the registered suggestion client sends the generic product name and nothing that identifies the user.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Install_Suggestions_ShouldSendTheGenericUserAgent()
	{
		var handler = StubHttpMessageHandler.Always(HttpStatusCode.OK, """{"features":[]}""");
		var services = new ServiceCollection();
		new InfrastructureServiceInstaller().Install(services, new ConfigurationBuilder().Build());
		services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = handler));
		using var provider = services.BuildServiceProvider(validateScopes: true);

		await provider.GetRequiredService<IAddressSuggestions>().SuggestAsync("Rue Neuve", 5, CancellationToken.None);

		handler.LastHeaders!.UserAgent.ToString().Should().Be("ParkingTracker/1.0");
		handler.LastHeaders.Authorization.Should().BeNull();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a suggestion client over a stub handler.
	/// </summary>
	/// <param name="handler">The stub that answers the requests.</param>
	/// <returns>The client.</returns>
	private static PhotonClient NewClient(StubHttpMessageHandler handler)
	{
		return new PhotonClient(new HttpClient(handler), SourceTimeouts.Default);
	}

	/// <summary>
	/// Looks for a file of the repository above the test output.
	/// </summary>
	/// <param name="relativePath">The path from the repository root.</param>
	/// <returns>The full path of the file.</returns>
	private static string FixturePath(string relativePath)
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			var candidate = Path.Combine(directory.FullName, relativePath);
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		throw new FileNotFoundException($"{relativePath} was not found above {AppContext.BaseDirectory}.");
	}
	#endregion
}
