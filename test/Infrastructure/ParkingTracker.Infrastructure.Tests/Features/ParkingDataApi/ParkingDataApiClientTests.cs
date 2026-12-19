using System.Globalization;
using System.Net;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using ParkingTracker.Infrastructure.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Infrastructure.Tests.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of <see cref="ParkingDataApiClient"/> against a stub of the API (architecture 5.5 and 5.7): the request addresses
///              and their invariant formatting, the mapping of answers back to domain values, the stale answer (503 with the problem
///              type <c>parking-data-stale</c>, or an entry that is not Fresh in a 200), every other failure as unavailable
///              without an exception, a cancel by the caller, and the City documents read from a fresh status request on every call, and the check of the age of the data
///              against the phone's clock (5.7): an entry older than the maximum age of its source is stale even when the server says Fresh.
/// </summary>
public sealed class ParkingDataApiClientTests
{
	#region Constants
	/// <summary>
	/// A fresh freshness list.
	/// </summary>
	private const string FreshJson = """[{"areaCode":"bruxelles","source":"Zones","verifiedAt":"2026-11-17T10:00:00+00:00","status":"Fresh"}]""";

	/// <summary>
	/// A freshness list with a stale entry.
	/// </summary>
	private const string StaleJson = """[{"areaCode":"bruxelles","source":"Zones","verifiedAt":"2026-11-10T10:00:00+00:00","status":"Stale"}]""";

	/// <summary>
	/// A problem document of data that is not fresh.
	/// </summary>
	private const string StaleProblem = """{"type":"parking-data-stale","title":"Parking data is out of date","status":503}""";

	/// <summary>
	/// One document of the status answer.
	/// </summary>
	private const string DocumentUrl = "https://www.bruxelles.be/sites/default/files/bxl/LOUISE.pdf";
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// The phone's clock: 17 November 2026, 11:00 UTC, an hour after the verification moment of <see cref="FreshJson"/>.
	/// </summary>
	private static readonly FixedTimeProvider Now = new(new DateTimeOffset(2026, 11, 17, 11, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);

	/// <summary>
	/// A box with six decimals.
	/// </summary>
	private static readonly GeoBox Box = new(50.825547, 4.363237, 50.827747, 4.366757);

	/// <summary>
	/// Builds the client over a stub of the API.
	/// </summary>
	/// <param name="respond">Answers a request.</param>
	/// <param name="handler">The stub, so that a test can read the requests.</param>
	/// <returns>The client.</returns>
	private static ParkingDataApiClient Create(Func<HttpRequestMessage, HttpResponseMessage> respond, out StubHttpMessageHandler handler)
	{
		handler = new StubHttpMessageHandler((request, _) => Task.FromResult(respond(request)));
		return new ParkingDataApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, new DefaultClientConfigProvider(), Now);
	}

	/// <summary>
	/// Builds the client over a stub that always answers the same.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="body">The body.</param>
	/// <returns>The client.</returns>
	private static ParkingDataApiClient Always(HttpStatusCode status, string body)
	{
		return Create(_ => StubHttpMessageHandler.Text(status, body), out _);
	}

	/// <summary>
	/// Builds the body of a zones answer.
	/// </summary>
	/// <param name="freshness">The freshness list.</param>
	/// <returns>The JSON.</returns>
	private static string ZonesBody(string freshness)
	{
		return $$"""{"zones":[{"id":"z1","frenchName":"Rue de la Loi","dutchName":"Wetstraat","municipality":"Bruxelles","colourCode":3,"zoneCode":"BRU4","polygons":[[[[1.5,2.5],[3.5,2.5],[3.5,4.5],[1.5,2.5]]]]}],"freshness":{{freshness}}}""";
	}

	/// <summary>
	/// Builds the body of a status answer with the document of <see cref="DocumentUrl"/>.
	/// </summary>
	/// <returns>The JSON.</returns>
	private static string StatusBody()
	{
		return $$"""{"documents":[{"url":"{{DocumentUrl}}","eTag":"\"abc\"","length":1234,"lastModified":"Mon, 02 Nov 2026 09:00:00 GMT","sha256":"{{new string('a', 64)}}"}],"checkedAt":"2026-11-17T09:00:00+00:00","freshness":[{"areaCode":"bruxelles","source":"CityDocuments","verifiedAt":"2026-11-17T09:00:00+00:00","status":"Fresh"}]}""";
	}
	#endregion

	#region Request Tests
	/// <summary>
	/// Verifies that the box is sent as minLon,minLat,maxLon,maxLat with a point and the precision the box has, whatever the culture.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WithABox_ShouldSendTheBoundingBoxInInvariantCulture()
	{
		var previous = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = new CultureInfo("fr-BE");
		try
		{
			var client = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, ZonesBody(FreshJson)), out var handler);

			var result = await client.GetZonesAsync(Box, CancellationToken.None);

			result.IsSuccess.Should().BeTrue();
			handler.Requests.Should().Equal("GET https://api.example.test/api/v1/zones?bbox=4.363237,50.825547,4.366757,50.827747");
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>
	/// Verifies the route and query of every box endpoint, of the rules with an escaped code and offset, and of the works.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_EveryEndpoint_ShouldAskForTheRouteAndQueryOfTheContract()
	{
		var client = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.NotFound, string.Empty), out var handler);
		var now = new DateTimeOffset(2026, 11, 17, 11, 0, 0, TimeSpan.FromHours(1));

		_ = await client.GetSpacesAsync(Box, CancellationToken.None);
		_ = await client.GetMaillesAsync(Box, CancellationToken.None);
		_ = await client.GetAddressPointsAsync(Box, CancellationToken.None);
		_ = await client.GetRulesAsync("IXE 7", now, CancellationToken.None);
		_ = await client.GetRulesAsync(null, now, CancellationToken.None);
		_ = await client.GetWorksAsync(Box, now, CancellationToken.None);
		_ = await client.GetCarParksAsync(Box, CancellationToken.None);
		_ = await client.GetChargersAsync(Box, CancellationToken.None);
		_ = await client.GetMailleOptionsAsync(CancellationToken.None);

		const string box = "bbox=4.363237,50.825547,4.366757,50.827747";
		const string at = "at=2026-11-17T11%3A00%3A00.0000000%2B01%3A00";
		handler.Requests.Select(request => request["GET https://api.example.test/api/v1/".Length..]).Should().Equal(
			$"reserved-spaces?{box}",
			$"mailles?{box}",
			$"address-points?{box}",
			$"parking-rules?code=IXE%207&{at}",
			$"parking-rules?{at}",
			$"works?{box}&{at}",
			$"car-parks?{box}",
			$"charging-points?{box}",
			"mailles/options");
	}

	/// <summary>
	/// Verifies that the maille options carry the municipality the client was given.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetMailleOptionsAsync_WithAMunicipality_ShouldSendIt()
	{
		var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(StubHttpMessageHandler.Text(HttpStatusCode.OK, """{"options":[{"zoneCode":"A1","nameFrench":"Maille A"}],"freshness":[{"areaCode":"x","source":"S","verifiedAt":"2026-11-17T09:00:00+00:00","status":"Fresh"}]}""")));
		var client = new ParkingDataApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, new DefaultClientConfigProvider(), Now, "ixelles");

		var result = await client.GetMailleOptionsAsync(CancellationToken.None);

		handler.Requests.Should().Equal("GET https://api.example.test/api/v1/mailles/options?municipality=ixelles");
		result.Value.Should().ContainSingle().Which.ZoneCode.Should().Be("A1");
	}
	#endregion

	#region Mapping Tests
	/// <summary>
	/// Verifies that a fresh zones answer is mapped back to the surfaces with their geometry as it was sent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WithAFreshAnswer_ShouldMapTheSurfaces()
	{
		var result = await Always(HttpStatusCode.OK, ZonesBody(FreshJson)).GetZonesAsync(Box, CancellationToken.None);

		var zone = result.Value.Should().ContainSingle().Which;
		zone.Id.Should().Be("z1");
		zone.FrenchName.Should().Be("Rue de la Loi");
		zone.ColourCode.Should().Be(3);
		zone.ZoneCode.Should().Be("BRU4");
		zone.Shape.Polygons.Should().ContainSingle().Which.Should().ContainSingle().Which.Select(point => (point.X, point.Y)).Should().Equal((1.5, 2.5), (3.5, 2.5), (3.5, 4.5), (1.5, 2.5));
	}

	/// <summary>
	/// Verifies that the key of the street segment of a surface is carried to the domain, and that an answer without the field (an
	/// older server) or with a null maps to no segment.
	/// </summary>
	/// <param name="segmentField">The text added to the surface of the answer.</param>
	/// <param name="expected">The segment the surface should carry.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(",\"segment\":\"0a1b2c3d4e5f6071\"", "0a1b2c3d4e5f6071")]
	[InlineData(",\"segment\":null", null)]
	[InlineData("", null)]
	public async Task GetZonesAsync_WithOrWithoutASegment_ShouldCarryTheKeyOrNull(string segmentField, string? expected)
	{
		var body = ZonesBody(FreshJson).Replace("[[[[1.5,2.5],[3.5,2.5],[3.5,4.5],[1.5,2.5]]]]", "[[[[1.5,2.5],[3.5,2.5],[3.5,4.5],[1.5,2.5]]]]" + segmentField, StringComparison.Ordinal);

		var result = await Always(HttpStatusCode.OK, body).GetZonesAsync(Box, CancellationToken.None);

		result.Value.Should().ContainSingle().Which.Segment.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the rules are mapped to a dictionary by code, with the days, type and tariff.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetRulesAsync_WithAFreshAnswer_ShouldMapTheRulesByCode()
	{
		const string body = """{"rules":[{"code":"BRU4","zoneType":"Payable","name":"Rule","paidDays":["Monday","Saturday"],"startHour":"09:00","endHour":"18:00","paidOnHolidays":true,"charge60":2.5,"freeTime":30,"maxTime":null,"fee":null}],"at":"2026-11-17T10:00:00+00:00","freshness":[{"areaCode":"region","source":"Rules","verifiedAt":"2026-11-17T09:00:00+00:00","status":"Fresh"}]}""";

		var result = await Always(HttpStatusCode.OK, body).GetRulesAsync(null, DateTimeOffset.UnixEpoch, CancellationToken.None);

		var rule = result.Value.Should().ContainKey("BRU4").WhoseValue;
		rule.Type.Should().Be(ZoneType.Payable);
		rule.PaidDays.Should().BeEquivalentTo([DayOfWeek.Monday, DayOfWeek.Saturday]);
		rule.Charge60.Should().Be(2.5m);
		rule.FreeTime.Should().Be(30);
		rule.MaxTime.Should().BeNull();
		rule.PaidOnHolidays.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that works keep their kind, points, surface and optional texts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetWorksAsync_WithAFreshAnswer_ShouldMapPointsAndSurfaces()
	{
		const string body = """{"works":[{"kind":"Works","points":[{"latitude":50.8,"longitude":4.3}],"polygons":null,"title":"T","where":"W","to":null,"from":"F","by":"B","link":"L"},{"kind":"Event","points":null,"polygons":[[[[1,2],[3,4]]]],"title":"E","where":"W2","to":"X","from":null,"by":"","link":""}],"at":"2026-11-17T10:00:00+00:00","freshness":[{"areaCode":"x","source":"S","verifiedAt":"2026-11-17T09:00:00+00:00","status":"Fresh"}]}""";

		var result = await Always(HttpStatusCode.OK, body).GetWorksAsync(Box, DateTimeOffset.UnixEpoch, CancellationToken.None);

		result.Value.Should().HaveCount(2);
		result.Value[0].Should().Match<WorkItem>(item => item.Kind == WorkKind.Works && item.Points![0] == new GeoPoint(50.8, 4.3) && item.Surface == null && item.From == "F" && item.To == null && item.By == "B");
		result.Value[1].Should().Match<WorkItem>(item => item.Kind == WorkKind.Event && item.Points == null && item.Surface != null && item.To == "X");
	}

	/// <summary>
	/// Verifies that an answer whose coordinate is not a pair is an unreadable answer, not an exception.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WithACoordinateThatIsNotAPair_ShouldFailAsUnavailable()
	{
		var body = ZonesBody(FreshJson).Replace("[1.5,2.5]", "[1.5]", StringComparison.Ordinal);

		var result = await Always(HttpStatusCode.OK, body).GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(ParkingApiFailures.UnavailableCode);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a 503 with the stale problem type is the stale failure, with the wording of a failed source.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_With503Stale_ShouldFailAsStale()
	{
		var result = await Always(HttpStatusCode.ServiceUnavailable, StaleProblem).GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be("ParkingApi.Stale");
		result.Error.Message.Should().Be("parking.brussels out of date");
	}

	/// <summary>
	/// Verifies that a freshness entry that is not Fresh in a 200 is the stale failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WithANonFreshEntryIn200_ShouldFailAsStale()
	{
		var result = await Always(HttpStatusCode.OK, ZonesBody(StaleJson)).GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
	}

	/// <summary>
	/// Verifies that an empty freshness list in a 200 fails closed as stale, since the server always names the datasets it used.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WithAnEmptyFreshnessListIn200_ShouldFailAsStale()
	{
		var result = await Always(HttpStatusCode.OK, ZonesBody("[]")).GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
	}

	/// <summary>
	/// Verifies that every other error status, and a 503 that is not the stale problem, is the unavailable failure with the status in
	/// the message.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="body">The body.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, "")]
	[InlineData(HttpStatusCode.RequestEntityTooLarge, """{"type":"box-too-large"}""")]
	[InlineData(HttpStatusCode.TooManyRequests, "")]
	[InlineData(HttpStatusCode.InternalServerError, "oops")]
	[InlineData(HttpStatusCode.ServiceUnavailable, """{"type":"other"}""")]
	[InlineData(HttpStatusCode.ServiceUnavailable, "not json")]
	public async Task GetZonesAsync_WithAnotherErrorStatus_ShouldFailAsUnavailable(HttpStatusCode status, string body)
	{
		var result = await Always(status, body).GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(ParkingApiFailures.UnavailableCode);
		result.Error.Message.Should().Be($"parking.brussels HTTP {(int)status}");
	}

	/// <summary>
	/// Verifies that an unreadable body of a 200 is the unavailable failure.
	/// </summary>
	/// <param name="body">The body.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("not json")]
	[InlineData("null")]
	[InlineData("""{"zones":[{"id":1}],"freshness":[]}""")]
	[InlineData("""{"zones":null,"freshness":[{"areaCode":"x","source":"S","verifiedAt":"2026-11-17T09:00:00+00:00","status":"Fresh"}]}""")]
	[InlineData("""{"zones":[],"freshness":null}""")]
	[InlineData("""{"zones":[{"id":"z","frenchName":"a","dutchName":"b","municipality":"m","colourCode":null,"zoneCode":null,"polygons":null}],"freshness":[{"areaCode":"x","source":"S","verifiedAt":"2026-11-17T09:00:00+00:00","status":"Fresh"}]}""")]
	public async Task GetZonesAsync_WithAnUnreadableBody_ShouldFailAsUnavailable(string body)
	{
		var result = await Always(HttpStatusCode.OK, body).GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(ParkingApiFailures.UnavailableCode);
	}

	/// <summary>
	/// Verifies that a network error is the unavailable failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WhenTheNetworkFails_ShouldFailAsUnavailable()
	{
		var handler = new StubHttpMessageHandler((_, _) => throw new HttpRequestException("down"));
		var client = new ParkingDataApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, new DefaultClientConfigProvider(), Now);

		var result = await client.GetZonesAsync(Box, CancellationToken.None);

		result.Error.Code.Should().Be(ParkingApiFailures.UnavailableCode);
		result.Error.Message.Should().Be("parking.brussels unreachable");
	}

	/// <summary>
	/// Verifies that the limit of the HTTP client is the unavailable failure, and a cancel by the caller is not swallowed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WhenTheLimitFiresOrTheCallerCancels_ShouldFailOrCancel()
	{
		var slow = new ParkingDataApiClient(new HttpClient(StubHttpMessageHandler.Silent()) { BaseAddress = new Uri("https://api.example.test/"), Timeout = TimeSpan.FromMilliseconds(50) }, new DefaultClientConfigProvider(), Now);
		var limited = await slow.GetZonesAsync(Box, CancellationToken.None);
		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		var cancelled = () => slow.GetZonesAsync(Box, source.Token);

		limited.Error.Code.Should().Be(ParkingApiFailures.UnavailableCode);
		limited.Error.Message.Should().Be("parking.brussels timed out");
		await cancelled.Should().ThrowAsync<OperationCanceledException>();
	}
	#endregion

	#region Age Of Data Tests
	/// <summary>
	/// Builds a freshness list with one entry the server calls Fresh.
	/// </summary>
	/// <param name="source">The name of the source.</param>
	/// <param name="verifiedAt">The verification moment as JSON, with its quotes, or <c>null</c>.</param>
	/// <returns>The JSON.</returns>
	private static string FreshAt(string source, string verifiedAt)
	{
		return $$"""[{"areaCode":"bruxelles","source":"{{source}}","verifiedAt":{{verifiedAt}},"status":"Fresh"}]""";
	}

	/// <summary>
	/// Verifies that data the server calls Fresh is stale when its verification moment is older than the maximum age of its source by the
	/// phone's clock, and fresh up to and including that age.
	/// </summary>
	/// <param name="verifiedAt">The verification moment.</param>
	/// <param name="isStale">Whether the answer is stale.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("2026-11-15T23:00:00+00:00", false)]
	[InlineData("2026-11-15T22:59:59+00:00", true)]
	[InlineData("2026-11-10T10:00:00+00:00", true)]
	[InlineData("2026-11-17T12:00:00+00:00", false)]
	public async Task GetZonesAsync_WhenTheVerificationMomentIsOlderThanTheMaximumAge_ShouldFailAsStale(string verifiedAt, bool isStale)
	{
		var result = await Always(HttpStatusCode.OK, ZonesBody(FreshAt("Zones", $"\"{verifiedAt}\""))).GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().Be(isStale);
		if (isStale)
		{
			result.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
		}
	}

	/// <summary>
	/// Verifies that every source has its own maximum age: roadworks are stale after 3 hours although the daily sources last 36.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetWorksAsync_WhenOlderThanTheThreeHoursOfRoadworks_ShouldFailAsStale()
	{
		const string works = """{"works":[],"at":"2026-11-17T10:00:00+00:00","freshness":""";
		var old = Always(HttpStatusCode.OK, works + FreshAt("Works", "\"2026-11-17T07:00:00+00:00\"") + "}");
		var recent = Always(HttpStatusCode.OK, works + FreshAt("Works", "\"2026-11-17T08:30:00+00:00\"") + "}");
		var at = Now.GetUtcNow();

		var oldResult = await old.GetWorksAsync(Box, at, CancellationToken.None);
		var recentResult = await recent.GetWorksAsync(Box, at, CancellationToken.None);

		oldResult.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
		recentResult.IsSuccess.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the maximum ages come from the configuration in force, not from a copy in the client.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WithAShorterMaximumAgeInTheConfiguration_ShouldFailAsStale()
	{
		var ages = ClientConfigSnapshot.Default.MaximumAges.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
		ages["Zones"] = TimeSpan.FromMinutes(30);
		var config = new DefaultClientConfigProvider(ClientConfigSnapshot.Default with { MaximumAges = ages });
		var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(StubHttpMessageHandler.Text(HttpStatusCode.OK, ZonesBody(FreshJson))));
		var client = new ParkingDataApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, config, Now);

		var result = await client.GetZonesAsync(Box, CancellationToken.None);

		result.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
	}

	/// <summary>
	/// Verifies that a source missing from the configuration in force takes the age of the built-in default, so a
	/// configuration without ages cannot let old data pass; a source neither knows is left to the server's word.
	/// </summary>
	/// <param name="source">The source in the answer.</param>
	/// <param name="verifiedAt">The verification moment as JSON, with its quotes.</param>
	/// <param name="isStale">Whether the answer is stale.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("Zones", "\"2026-11-17T10:00:00+00:00\"", false)]
	[InlineData("Zones", "\"2026-11-10T10:00:00+00:00\"", true)]
	[InlineData("Future", "\"2026-11-10T10:00:00+00:00\"", false)]
	public async Task GetZonesAsync_WhenTheSourceIsMissingFromTheConfiguration_ShouldUseTheDefaultAge(string source, string verifiedAt, bool isStale)
	{
		var config = new DefaultClientConfigProvider(ClientConfigSnapshot.Default with { MaximumAges = new Dictionary<string, TimeSpan>(StringComparer.Ordinal) });
		var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(StubHttpMessageHandler.Text(HttpStatusCode.OK, ZonesBody(FreshAt(source, verifiedAt)))));
		var client = new ParkingDataApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, config, Now);

		var result = await client.GetZonesAsync(Box, CancellationToken.None);

		result.IsFailure.Should().Be(isStale);
	}

	/// <summary>
	/// Verifies that an entry the server calls Fresh without a verification moment cannot be checked, so it fails closed as stale.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZonesAsync_WithFreshButNoVerificationMoment_ShouldFailAsStale()
	{
		var result = await Always(HttpStatusCode.OK, ZonesBody(FreshAt("Zones", "null"))).GetZonesAsync(Box, CancellationToken.None);

		result.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
	}

	/// <summary>
	/// Verifies that the guards of the constructor reject missing arguments.
	/// </summary>
	[Fact]
	public void Constructor_WithAMissingArgument_ShouldThrow()
	{
		using var http = new HttpClient();
		var noHttp = () => new ParkingDataApiClient(null!, new DefaultClientConfigProvider(), Now); // null on purpose: proves the guard clause rejects it
		var noConfig = () => new ParkingDataApiClient(http, null!, Now); // null on purpose: proves the guard clause rejects it
		var noClock = () => new ParkingDataApiClient(http, new DefaultClientConfigProvider(), null!); // null on purpose: proves the guard clause rejects it

		noHttp.Should().Throw<ArgumentNullException>();
		noConfig.Should().Throw<ArgumentNullException>();
		noClock.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Official Document Tests
	/// <summary>
	/// Verifies that a document of the status answer has the stored headers and counts as a downloaded PDF; the list is read again for every call, never kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Documents_ForAStoredDocument_ShouldAnswerItsHeadersAndFingerprintFromAFreshRequestEachTime()
	{
		var client = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, StatusBody()), out var handler);

		var headers = await client.GetHeadersAsync(DocumentUrl, CancellationToken.None);
		var download = await client.DownloadAsync(DocumentUrl, CancellationToken.None);

		headers.Value.Should().Be(new ParkingTracker.Application.Features.Sectors.Abstractions.DocumentHeaders(200, "\"abc\"", "Mon, 02 Nov 2026 09:00:00 GMT"));
		download.Value.IsPdf.Should().BeTrue();
		download.Value.Sha256.Should().Be(new string('a', 64));
		handler.Requests.Should().Equal("GET https://api.example.test/api/v1/official-lists/status", "GET https://api.example.test/api/v1/official-lists/status");
	}

	/// <summary>
	/// Verifies that a document the server does not hold is a 404 for the headers and a failure for the download.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Documents_ForAnUnknownDocument_ShouldBeNotFoundAndFailTheDownload()
	{
		var client = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.OK, StatusBody()), out _);

		var headers = await client.GetHeadersAsync(DocumentUrl + "x", CancellationToken.None);
		var download = await client.DownloadAsync(DocumentUrl + "x", CancellationToken.None);

		headers.Value.HttpStatus.Should().Be(404);
		headers.Value.ETag.Should().BeNull();
		download.IsFailure.Should().BeTrue();
		download.Error.Code.Should().Be(ParkingApiFailures.UnavailableCode);
	}

	/// <summary>
	/// Verifies that a failed status read is not kept: the next call asks again and can succeed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Documents_AfterAFailedStatusRead_ShouldAskAgainOnTheNextCall()
	{
		var calls = 0;
		var client = Create(_ => ++calls == 1 ? StubHttpMessageHandler.Text(HttpStatusCode.InternalServerError, string.Empty) : StubHttpMessageHandler.Text(HttpStatusCode.OK, StatusBody()), out var handler);

		var failed = await client.GetHeadersAsync(DocumentUrl, CancellationToken.None);
		var retried = await client.GetHeadersAsync(DocumentUrl, CancellationToken.None);
		var kept = await client.DownloadAsync(DocumentUrl, CancellationToken.None);

		failed.IsFailure.Should().BeTrue();
		retried.Value.HttpStatus.Should().Be(200);
		kept.IsSuccess.Should().BeTrue();
		handler.Requests.Should().HaveCount(3);
	}

	/// <summary>
	/// Verifies that stale documents (503) fail both calls as stale, each asking again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Documents_WhenTheStatusIsStale_ShouldFailBothCalls()
	{
		var client = Create(_ => StubHttpMessageHandler.Text(HttpStatusCode.ServiceUnavailable, StaleProblem), out var handler);

		var headers = await client.GetHeadersAsync(DocumentUrl, CancellationToken.None);
		var download = await client.DownloadAsync(DocumentUrl, CancellationToken.None);

		headers.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
		download.Error.Code.Should().Be(ParkingApiFailures.StaleCode);
		handler.Requests.Should().HaveCount(2);
	}
	#endregion
}
