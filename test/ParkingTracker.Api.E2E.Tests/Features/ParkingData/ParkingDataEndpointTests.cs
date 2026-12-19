using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the read-only data endpoints (architecture 5.5, ADR-0011) on the real API composition and a real
///              PostGIS server: the sign-in they need, the stale answer (503, problem type <c>parking-data-stale</c>) for nothing
///              published, an old dataset and one stale area among fresh ones, the 200 with rows, envelope, strong ETag and cache
///              header, the 304 for a matching tag (never for stale data), the 400 for a bad or oversized box, the time filters, the
///              seven days of the map layers, the freshness report, and the rate limit of the data policy.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ParkingDataEndpointTests
{
	#region Constants
	/// <summary>
	/// The Google subject the tests sign in with.
	/// </summary>
	private const string Subject = "google-subject-data";

	/// <summary>
	/// The Google subject of a second user.
	/// </summary>
	private const string OtherSubject = "google-subject-data-other";

	/// <summary>
	/// The media type of a problem document.
	/// </summary>
	private const string ProblemMediaType = "application/problem+json";

	/// <summary>
	/// The type of the problem of data that is not fresh.
	/// </summary>
	private const string StaleType = "parking-data-stale";
	#endregion

	#region Static Instances
	/// <summary>
	/// Every data route with a valid query.
	/// </summary>
	private static readonly string[] DataRouteList =
	[
		"/api/v1/zones?bbox=" + ParkingDataSeeder.Box,
		"/api/v1/reserved-spaces?bbox=" + ParkingDataSeeder.Box,
		"/api/v1/mailles?bbox=" + ParkingDataSeeder.Box,
		"/api/v1/mailles/options?municipality=ixelles",
		"/api/v1/address-points?bbox=" + ParkingDataSeeder.Box,
		"/api/v1/parking-rules",
		"/api/v1/works?bbox=" + ParkingDataSeeder.Box,
		"/api/v1/car-parks?bbox=" + ParkingDataSeeder.Box,
		"/api/v1/charging-points?bbox=" + ParkingDataSeeder.Box,
		"/api/v1/official-lists/status",
	];
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ParkingDataEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Access Tests
	/// <summary>
	/// Verifies that every data endpoint answers 401 without an access token, even when data is published, and that the answer is a
	/// problem and not data.
	/// </summary>
	/// <param name="route">The route with its query.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(AllRoutes))]
	public async Task Get_WithoutAccessToken_ShouldAnswer401(string route)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));

		var response = await GetAsync(harness, route, null);

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		response.Headers.ETag.Should().BeNull();
	}
	#endregion

	#region Stale Tests
	/// <summary>
	/// Verifies that every data endpoint answers 503 with the problem type parking-data-stale when nothing is published, and that a
	/// missing dataset is never an empty 200.
	/// </summary>
	/// <param name="route">The route with its query.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(DataRoutes))]
	public async Task Get_WithNothingPublished_ShouldAnswer503Stale(string route)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await GetAsync(harness, route, device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		response.Content.Headers.ContentType?.MediaType.Should().Be(ProblemMediaType);
		using var problem = await ReadAsync(response);
		problem.RootElement.GetProperty("type").GetString().Should().Be(StaleType);
		problem.RootElement.GetProperty("status").GetInt32().Should().Be(503);
		response.Headers.ETag.Should().BeNull();
		response.Headers.CacheControl?.NoStore.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a dataset verified 40 hours ago is 503 for a daily source, naming the area, and that the stale answer is never
	/// a 304, even for the tag of the answer that was fresh before.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WhenTheDatasetGoesStale_ShouldAnswer503EvenForAMatchingTag()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-1), "ixelles");
		await seeder.PublishZonesAsync("ixelles", DateTimeOffset.UtcNow.AddHours(-1));
		var fresh = await GetAsync(harness, ZonesRoute, device.AccessToken);
		var tag = fresh.Headers.ETag!;
		await AgeDatasetsAsync(harness, TimeSpan.FromHours(40));

		var stale = await GetAsync(harness, ZonesRoute, device.AccessToken, tag.ToString());

		fresh.StatusCode.Should().Be(HttpStatusCode.OK);
		stale.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		using var problem = await ReadAsync(stale);
		problem.RootElement.GetProperty("type").GetString().Should().Be(StaleType);
		problem.RootElement.GetProperty("detail").GetString().Should().Contain("ixelles").And.Contain("Stale");
	}

	/// <summary>
	/// Verifies that a stale municipality whose outline the box touches refuses the answer, even when another touched area is fresh
	/// (architecture 3.3, 5.5).
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithOneStaleAreaAmongFreshOnes_ShouldAnswer503()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-1), "bruxelles", "ixelles");
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));
		await seeder.PublishZonesAsync("ixelles", DateTimeOffset.UtcNow.AddHours(-50));

		var response = await GetAsync(harness, ZonesRoute, device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
	}

	/// <summary>
	/// Verifies that a stale municipality whose outline the box does not touch is ignored: the box is answered from the fresh one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithAStaleAreaTheBoxDoesNotTouch_ShouldAnswer200FromTheTouchedOne()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-1), "bruxelles");
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));
		await seeder.PublishZonesAsync("ixelles", DateTimeOffset.UtcNow.AddHours(-50));

		var response = await GetAsync(harness, ZonesRoute, device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		using var body = await ReadAsync(response);
		body.RootElement.GetProperty("freshness").EnumerateArray().Select(entry => entry.GetProperty("areaCode").GetString()).Should().Equal("region", "bruxelles");
	}

	/// <summary>
	/// Verifies that a touched municipality that never published the source is a 503 naming it as missing, and that missing
	/// outlines are a 503 too.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithATouchedAreaWithoutDataOrWithoutOutlines_ShouldAnswer503()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));
		var withoutOutlines = await GetAsync(harness, ZonesRoute, device.AccessToken);
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-1), "bruxelles", "uccle");

		var withoutData = await GetAsync(harness, ZonesRoute, device.AccessToken);

		withoutOutlines.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		withoutData.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		using var problem = await ReadAsync(withoutData);
		problem.RootElement.GetProperty("detail").GetString().Should().Contain("uccle Zones Missing");
	}
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that a published dataset answers 200 with the rows inside the box only, the freshness envelope, a strong quoted ETag
	/// and the private five-minute cache header, and that the geometry keeps its EPSG:3857 coordinates as pairs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Zones_WithAPublishedDataset_ShouldAnswerRowsEnvelopeAndHeaders()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var verifiedAt = DateTimeOffset.UtcNow.AddHours(-1);
		await seeder.PublishOutlinesAsync(verifiedAt, "bruxelles");
		await seeder.PublishZonesAsync("bruxelles", verifiedAt);

		var response = await GetAsync(harness, ZonesRoute, device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.ETag.Should().NotBeNull();
		response.Headers.ETag.IsWeak.Should().BeFalse();
		response.Headers.ETag.Tag.Should().MatchRegex("^\"[0-9a-f]{32}-en\"$");
		response.Headers.CacheControl.Should().NotBeNull();
		response.Headers.CacheControl.Private.Should().BeTrue();
		response.Headers.CacheControl.MaxAge.Should().Be(TimeSpan.FromSeconds(300));
		using var body = await ReadAsync(response);
		var zones = body.RootElement.GetProperty("zones");
		zones.GetArrayLength().Should().Be(1);
		zones[0].GetProperty("id").GetString().Should().Be("in");
		zones[0].GetProperty("zoneCode").GetString().Should().Be("A1");
		zones[0].GetProperty("segment").ValueKind.Should().Be(JsonValueKind.Null, "no segment is built yet");
		var corner = zones[0].GetProperty("polygons")[0][0][0];
		corner.GetArrayLength().Should().Be(2);
		corner[0].GetDouble().Should().BeInRange(480000, 490000, "EPSG:3857 metres, not degrees");
		var freshness = body.RootElement.GetProperty("freshness").EnumerateArray().ToList();
		freshness.Select(item => item.GetProperty("source").GetString()).Should().Equal("AreaOutlines", "Zones");
		var entry = freshness[1];
		entry.GetProperty("areaCode").GetString().Should().Be("bruxelles");
		entry.GetProperty("source").GetString().Should().Be("Zones");
		entry.GetProperty("status").GetString().Should().Be("Fresh");
		entry.GetProperty("verifiedAt").GetDateTimeOffset().Should().BeCloseTo(verifiedAt, TimeSpan.FromSeconds(1));
	}

	/// <summary>
	/// Verifies that, once the segments are built, each zone surface carries the key of the segment that holds it, the same on a second read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Zones_WithBuiltSegments_ShouldCarryTheSegmentKeyOfEachSurface()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var verifiedAt = DateTimeOffset.UtcNow.AddHours(-1);
		await seeder.PublishOutlinesAsync(verifiedAt, "bruxelles");
		await seeder.PublishTwoZonesInTheBoxAsync("bruxelles", verifiedAt);
		var keys = await seeder.BuildSegmentsAsync();

		var first = await ReadAsync(await GetAsync(harness, ZonesRoute, device.AccessToken));
		var second = await ReadAsync(await GetAsync(harness, ZonesRoute, device.AccessToken));

		keys.Should().HaveCount(2, "the two surfaces have two street names");
		var firstKeys = first.RootElement.GetProperty("zones").EnumerateArray().Select(zone => zone.GetProperty("segment").GetString()).ToList();
		var secondKeys = second.RootElement.GetProperty("zones").EnumerateArray().Select(zone => zone.GetProperty("segment").GetString()).ToList();
		firstKeys.Should().HaveCount(2).And.OnlyContain(key => key != null && key.Length == 16);
		firstKeys.Should().OnlyHaveUniqueItems().And.BeEquivalentTo(keys);
		secondKeys.Should().Equal(firstKeys);
	}

	/// <summary>
	/// Verifies that the entity tag of the zones follows the segment keys: a tag taken before the segments are rebuilt no longer
	/// matches after it, even though no new snapshot was published, the new answer carries the new key, and its own tag gives a 304.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Zones_AfterARebuildOfTheSegments_ShouldAnswerTheNewKeyThenNotModified()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var verifiedAt = DateTimeOffset.UtcNow.AddHours(-1);
		await seeder.PublishOutlinesAsync(verifiedAt, "bruxelles");
		await seeder.PublishZonesAsync("bruxelles", verifiedAt);
		_ = await seeder.BuildSegmentsAsync();
		var before = await GetAsync(harness, ZonesRoute, device.AccessToken);
		var beforeTag = before.Headers.ETag!.ToString();
		var unchanged = await GetAsync(harness, ZonesRoute, device.AccessToken, beforeTag);

		await seeder.ReplaceSegmentKeysAsync();
		var after = await GetAsync(harness, ZonesRoute, device.AccessToken, beforeTag);
		var again = await GetAsync(harness, ZonesRoute, device.AccessToken, after.Headers.ETag!.ToString());

		unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);
		after.StatusCode.Should().Be(HttpStatusCode.OK);
		after.Headers.ETag.ToString().Should().NotBe(beforeTag);
		(await ReadAsync(after)).RootElement.GetProperty("zones")[0].GetProperty("segment").GetString().Should().StartWith("f");
		again.StatusCode.Should().Be(HttpStatusCode.NotModified);
	}

	/// <summary>
	/// Verifies that a box that misses every row of a published dataset is an empty 200 with its freshness, not a 503.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Zones_WithABoxThatMissesEveryRow_ShouldAnswerAnEmptyList()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-1), "bruxelles");
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));

		var response = await GetAsync(harness, "/api/v1/zones?bbox=4.24,50.76,4.26,50.78", device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		using var body = await ReadAsync(response);
		body.RootElement.GetProperty("zones").GetArrayLength().Should().Be(0);
		body.RootElement.GetProperty("freshness").GetArrayLength().Should().Be(2);
	}

	/// <summary>
	/// Verifies the other box datasets answer their rows inside the box with their envelope.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_BoxDatasets_WithPublishedData_ShouldAnswerTheRowsInsideTheBox()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var recent = DateTimeOffset.UtcNow.AddHours(-1);
		await seeder.PublishOutlinesAsync(recent, "bruxelles");
		await seeder.PublishSpacesAsync("bruxelles", recent);
		await seeder.PublishMaillesAsync("region", recent);
		await seeder.PublishAddressPointsAsync("bruxelles", recent);

		using var spaces = await ReadAsync(await GetAsync(harness, "/api/v1/reserved-spaces?bbox=" + ParkingDataSeeder.Box, device.AccessToken));
		using var mailles = await ReadAsync(await GetAsync(harness, "/api/v1/mailles?bbox=" + ParkingDataSeeder.Box, device.AccessToken));
		using var addresses = await ReadAsync(await GetAsync(harness, "/api/v1/address-points?bbox=" + ParkingDataSeeder.Box, device.AccessToken));

		spaces.RootElement.GetProperty("spaces").EnumerateArray().Should().ContainSingle().Which.GetProperty("reservationType").GetInt32().Should().Be(4);
		mailles.RootElement.GetProperty("mailles").GetArrayLength().Should().Be(2, "the maille at the far point is outside the box");
		addresses.RootElement.GetProperty("addressPoints").EnumerateArray().Should().ContainSingle().Which.GetProperty("houseNumber").GetInt32().Should().Be(16);
	}

	/// <summary>
	/// Verifies that the options are one per zone code of the region mailles for any valid municipality, that they are 503 until the
	/// mailles are published, and that a code that is not an area code is 400.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_MailleOptions_ShouldAnswerOneOptionPerZoneCodeOfTheRegionMailles()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var unpublished = await GetAsync(harness, "/api/v1/mailles/options?municipality=ixelles", device.AccessToken);
		await seeder.PublishMaillesAsync("region", DateTimeOffset.UtcNow.AddHours(-1));

		var known = await GetAsync(harness, "/api/v1/mailles/options?municipality=ixelles", device.AccessToken);
		var other = await GetAsync(harness, "/api/v1/mailles/options?municipality=uccle", device.AccessToken);
		var invalid = await GetAsync(harness, "/api/v1/mailles/options?municipality=Not%20A%20Code", device.AccessToken);
		var region = await GetAsync(harness, "/api/v1/mailles/options?municipality=region", device.AccessToken);

		known.StatusCode.Should().Be(HttpStatusCode.OK);
		using var body = await ReadAsync(known);
		body.RootElement.GetProperty("options").EnumerateArray().Select(option => option.GetProperty("zoneCode").GetString()).Should().Equal("A1", "B2");
		unpublished.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		other.StatusCode.Should().Be(HttpStatusCode.OK);
		invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		region.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}
	#endregion

	#region Time Filter Tests
	/// <summary>
	/// Verifies that the rule in force is answered now and in the past, a code narrows the answer, the moment is echoed with its
	/// offset, and a moment that is not a date is 400.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ParkingRules_ShouldAnswerTheRulesInForceAtTheMoment()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishRulesAsync(DateTimeOffset.UtcNow.AddHours(-1));

		using var now = await ReadAsync(await GetAsync(harness, "/api/v1/parking-rules", device.AccessToken));
		using var past = await ReadAsync(await GetAsync(harness, "/api/v1/parking-rules?code=A1&at=2026-10-15T12:00:00%2B02:00", device.AccessToken));
		var invalid = await GetAsync(harness, "/api/v1/parking-rules?at=yesterday", device.AccessToken);
		var invalidBody = await invalid.Content.ReadAsStringAsync();

		now.RootElement.GetProperty("rules").EnumerateArray().Select(rule => rule.GetProperty("name").GetString()).Should().Equal("new", "only");
		now.RootElement.GetProperty("rules")[0].GetProperty("paidDays").EnumerateArray().Select(day => day.GetString()).Should().Equal("Monday", "Tuesday");
		now.RootElement.GetProperty("at").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
		past.RootElement.GetProperty("rules").EnumerateArray().Should().ContainSingle().Which.GetProperty("name").GetString().Should().Be("old");
		past.RootElement.GetProperty("at").GetString().Should().StartWith("2026-10-15T12:00:00");
		invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		invalidBody.Should().NotContain("yesterday", "a refused value is never echoed");
	}

	/// <summary>
	/// Verifies that two explicit moments of the same minute are two representations with two tags, and that the same moment is the
	/// same tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ParkingRules_WithTwoMomentsInOneMinute_ShouldAnswerTwoTags()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishRulesAsync(DateTimeOffset.UtcNow.AddHours(-1));

		var first = await GetAsync(harness, "/api/v1/parking-rules?at=2026-10-15T12:00:05Z", device.AccessToken);
		var second = await GetAsync(harness, "/api/v1/parking-rules?at=2026-10-15T12:00:06Z", device.AccessToken);
		var again = await GetAsync(harness, "/api/v1/parking-rules?at=2026-10-15T12:00:05Z", device.AccessToken);

		first.Headers.ETag.Should().NotBeNull();
		second.Headers.ETag!.Tag.Should().NotBe(first.Headers.ETag.Tag);
		again.Headers.ETag!.Tag.Should().Be(first.Headers.ETag.Tag);
	}

	/// <summary>
	/// Verifies that an at that is not a moment is refused on the works too, without echoing it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Works_WithAnAtThatIsNotAMoment_ShouldAnswer400WithoutEchoingIt()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await GetAsync(harness, "/api/v1/works?bbox=" + ParkingDataSeeder.Box + "&at=lastweek", device.AccessToken);
		var body = await response.Content.ReadAsStringAsync();

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		body.Should().NotContain("lastweek");
	}

	/// <summary>
	/// Verifies that only the works active at the moment are answered, and that works are stale after three hours.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Works_ShouldAnswerTheWorksActiveAtTheMomentAndGoStaleAfterThreeHours()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishWorksAsync(DateTimeOffset.UtcNow.AddHours(-1));

		using var active = await ReadAsync(await GetAsync(harness, "/api/v1/works?bbox=" + ParkingDataSeeder.Box, device.AccessToken));
		using var january2020 = await ReadAsync(await GetAsync(harness, "/api/v1/works?bbox=" + ParkingDataSeeder.Box + "&at=2020-01-15T12:00:00%2B01:00", device.AccessToken));
		await AgeDatasetsAsync(harness, TimeSpan.FromHours(4));
		var stale = await GetAsync(harness, "/api/v1/works?bbox=" + ParkingDataSeeder.Box, device.AccessToken);

		active.RootElement.GetProperty("works").EnumerateArray().Select(work => work.GetProperty("title").GetString()).Should().Equal("Resurfacing");
		january2020.RootElement.GetProperty("works").EnumerateArray().Select(work => work.GetProperty("title").GetString()).Should().BeEquivalentTo("Resurfacing", "Old works");
		stale.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
	}

	/// <summary>
	/// Verifies that the tag of a data answer carries the language of the request and the answer says it varies by Accept-Language, so that a 304 never serves the titles of one language to another.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Works_ShouldTagTheAnswerByLanguageAndNeverAnswer304ForAnotherLanguage()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishWorksAsync(DateTimeOffset.UtcNow.AddHours(-1));
		var route = "/api/v1/works?bbox=" + ParkingDataSeeder.Box;

		var english = await GetAsync(harness, route, device.AccessToken);
		var dutch = await GetAsync(harness, route, device.AccessToken, language: "nl");
		var dutchAgain = await GetAsync(harness, route, device.AccessToken, english.Headers.ETag!.ToString(), "nl");
		var englishAgain = await GetAsync(harness, route, device.AccessToken, english.Headers.ETag.ToString(), "en");

		english.Headers.ETag.Tag.Should().EndWith("-en\"");
		dutch.Headers.ETag!.Tag.Should().EndWith("-nl\"");
		english.Headers.Vary.Should().Contain("Accept-Language");
		dutchAgain.StatusCode.Should().Be(HttpStatusCode.OK);
		englishAgain.StatusCode.Should().Be(HttpStatusCode.NotModified);
	}
	#endregion

	#region Map Layer And Report Tests
	/// <summary>
	/// Verifies that the map layers are served at five days old, where a daily source would be stale, with asOf.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_MapLayers_FiveDaysOld_ShouldStillBeServedWithAsOf()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var verifiedAt = DateTimeOffset.UtcNow.AddDays(-5);
		await seeder.PublishMapLayersAsync(verifiedAt);

		using var carParks = await ReadAsync(await GetAsync(harness, "/api/v1/car-parks?bbox=" + ParkingDataSeeder.Box, device.AccessToken));
		using var chargers = await ReadAsync(await GetAsync(harness, "/api/v1/charging-points?bbox=" + ParkingDataSeeder.Box, device.AccessToken));

		carParks.RootElement.GetProperty("carParks").EnumerateArray().Should().ContainSingle().Which.GetProperty("name").GetString().Should().Be("Parking Centre");
		carParks.RootElement.GetProperty("asOf").GetDateTimeOffset().Should().BeCloseTo(verifiedAt, TimeSpan.FromSeconds(1));
		chargers.RootElement.GetProperty("chargingPoints").EnumerateArray().Should().ContainSingle().Which.GetProperty("power").GetString().Should().Be("22 kW");
	}

	/// <summary>
	/// Verifies that the fingerprints of the City documents are answered while fresh and refused after seven hours.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_OfficialListsStatus_ShouldFollowTheSevenHourLimit()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishDocumentsAsync(DateTimeOffset.UtcNow.AddHours(-6));
		var fresh = await GetAsync(harness, "/api/v1/official-lists/status", device.AccessToken);
		await AgeDatasetsAsync(harness, TimeSpan.FromHours(8));
		var stale = await GetAsync(harness, "/api/v1/official-lists/status", device.AccessToken);

		fresh.StatusCode.Should().Be(HttpStatusCode.OK);
		using var body = await ReadAsync(fresh);
		body.RootElement.GetProperty("documents").EnumerateArray().Should().ContainSingle().Which.GetProperty("sha256").GetString().Should().HaveLength(64);
		stale.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
	}

	/// <summary>
	/// Verifies that the freshness report answers 200 whatever the status, lists every source of the published areas with Missing
	/// for what was never published, and is not cached.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Freshness_ShouldReportEverySourceWhateverTheStatus()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var empty = await GetAsync(harness, "/api/v1/freshness", device.AccessToken);
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-50));
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-1), "bruxelles");

		var response = await GetAsync(harness, "/api/v1/freshness", device.AccessToken);

		empty.StatusCode.Should().Be(HttpStatusCode.OK);
		using var none = await ReadAsync(empty);
		none.RootElement.GetProperty("entries").GetArrayLength().Should().Be(0);
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.CacheControl!.NoCache.Should().BeTrue();
		using var body = await ReadAsync(response);
		var entries = body.RootElement.GetProperty("entries").EnumerateArray().ToList();
		EntryOf(entries, "Zones").GetProperty("status").GetString().Should().Be("Stale");
		EntryOf(entries, "AddressPoints").GetProperty("status").GetString().Should().Be("Missing");
		EntryOf(entries, "AreaOutlines").GetProperty("status").GetString().Should().Be("Fresh");
		EntryOf(entries, "CityDocuments").GetProperty("verifiedAt").ValueKind.Should().Be(JsonValueKind.Null);
	}
	#endregion

	#region Cache Tests
	/// <summary>
	/// Verifies that a matching If-None-Match, strong, weak, in a list or as a star, answers 304 without a body and with the tag, while
	/// another tag answers 200, and that a new publication changes the tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithAMatchingTag_ShouldAnswer304AndANewSnapshotChangesTheTag()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-2), "bruxelles");
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-2));
		var first = await GetAsync(harness, ZonesRoute, device.AccessToken);
		var tag = first.Headers.ETag!.Tag;

		var strong = await GetAsync(harness, ZonesRoute, device.AccessToken, tag);
		var weak = await GetAsync(harness, ZonesRoute, device.AccessToken, "W/" + tag);
		var list = await GetAsync(harness, ZonesRoute, device.AccessToken, "\"other\", " + tag);
		var star = await GetAsync(harness, ZonesRoute, device.AccessToken, "*");
		var different = await GetAsync(harness, ZonesRoute, device.AccessToken, "\"other\"");
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));
		var republished = await GetAsync(harness, ZonesRoute, device.AccessToken, tag);
		var otherBox = await GetAsync(harness, "/api/v1/zones?bbox=4.34,50.84,4.36,50.87", device.AccessToken);

		first.StatusCode.Should().Be(HttpStatusCode.OK);
		foreach (var answer in new[] { strong, weak, list, star })
		{
			answer.StatusCode.Should().Be(HttpStatusCode.NotModified);
			answer.Headers.ETag!.Tag.Should().Be(tag);
			answer.Headers.CacheControl!.MaxAge.Should().Be(TimeSpan.FromSeconds(300));
			(await answer.Content.ReadAsStringAsync()).Should().BeEmpty();
		}

		different.StatusCode.Should().Be(HttpStatusCode.OK);
		republished.StatusCode.Should().Be(HttpStatusCode.OK);
		republished.Headers.ETag!.Tag.Should().NotBe(tag);
		otherBox.Headers.ETag!.Tag.Should().NotBe(republished.Headers.ETag.Tag, "another box is another representation");
	}
	#endregion

	#region Box Tests
	/// <summary>
	/// Verifies that a missing, malformed, reversed, outside or oversized box is 400 as a validation problem that does not repeat the
	/// box, on every box endpoint, with data published.
	/// </summary>
	/// <param name="route">The route.</param>
	/// <param name="query">The query that is refused.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("/api/v1/zones", "")]
	[InlineData("/api/v1/zones", "?bbox=")]
	[InlineData("/api/v1/zones", "?bbox=4.34,50.84,4.36")]
	[InlineData("/api/v1/zones", "?bbox=a,b,c,d")]
	[InlineData("/api/v1/zones", "?bbox=4.36,50.84,4.34,50.86")]
	[InlineData("/api/v1/zones", "?bbox=1,2,3,4")]
	[InlineData("/api/v1/zones", "?bbox=4.23,50.75,4.49,50.93")]
	[InlineData("/api/v1/reserved-spaces", "?bbox=4.30,50.80,4.40,50.86")]
	[InlineData("/api/v1/mailles", "")]
	[InlineData("/api/v1/address-points", "?bbox=4.30,50.80,4.35,50.86")]
	[InlineData("/api/v1/works", "?bbox=4.20,50.84,4.36,50.86")]
	[InlineData("/api/v1/car-parks", "?bbox=NaN,50.84,4.36,50.86")]
	[InlineData("/api/v1/charging-points", "")]
	public async Task Get_WithABadBox_ShouldAnswer400(string route, string query)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));

		var response = await GetAsync(harness, route + query, device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		response.Content.Headers.ContentType?.MediaType.Should().Be(ProblemMediaType);
		var text = await response.Content.ReadAsStringAsync();
		text.Should().Contain("BoundingBox");
		if (query.Contains("1,2,3,4", StringComparison.Ordinal))
		{
			text.Should().NotContain("1,2,3,4", "a refusal never repeats the box");
		}
	}

	/// <summary>
	/// Verifies that boxes on the limits are served: the largest allowed box and a box on the edge of Brussels.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("4.30,50.80,4.38,50.85")]
	[InlineData("4.23,50.75,4.25,50.77")]
	public async Task Get_WithABoxOnTheLimits_ShouldAnswer200(string box)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-1), "bruxelles");
		await seeder.PublishZonesAsync("bruxelles", DateTimeOffset.UtcNow.AddHours(-1));

		var response = await GetAsync(harness, "/api/v1/zones?bbox=" + box, device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
	}
	#endregion

	#region Row Cap Tests
	/// <summary>
	/// Verifies the cap of the street surfaces: 3000 rows in the box are served, 3001 are 413 with the problem type
	/// <c>box-too-large</c>, never cached, and the answer does not repeat the box.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Zones_AtAndAboveTheCap_ShouldAnswer200Then413()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var route = "/api/v1/zones?bbox=" + ParkingDataSeeder.Box;
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-2), "bruxelles");
		await seeder.PublishManyZonesAsync("bruxelles", 3000, DateTimeOffset.UtcNow.AddHours(-2));

		var atCap = await GetAsync(harness, route, device.AccessToken);
		await seeder.PublishManyZonesAsync("bruxelles", 3001, DateTimeOffset.UtcNow.AddHours(-1));
		var aboveCap = await GetAsync(harness, route, device.AccessToken);

		atCap.StatusCode.Should().Be(HttpStatusCode.OK);
		await AssertBoxTooLargeAsync(aboveCap);
	}

	/// <summary>
	/// Verifies the cap of every other layer: 5000 spaces in the box are served, 5001 are 413 with the problem type
	/// <c>box-too-large</c>.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ReservedSpaces_AtAndAboveTheCap_ShouldAnswer200Then413()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var route = "/api/v1/reserved-spaces?bbox=" + ParkingDataSeeder.Box;
		await seeder.PublishOutlinesAsync(DateTimeOffset.UtcNow.AddHours(-2), "bruxelles");
		await seeder.PublishManySpacesAsync("bruxelles", 5000, DateTimeOffset.UtcNow.AddHours(-2));

		var atCap = await GetAsync(harness, route, device.AccessToken);
		await seeder.PublishManySpacesAsync("bruxelles", 5001, DateTimeOffset.UtcNow.AddHours(-1));
		var aboveCap = await GetAsync(harness, route, device.AccessToken);

		atCap.StatusCode.Should().Be(HttpStatusCode.OK);
		await AssertBoxTooLargeAsync(aboveCap);
	}
	#endregion

	#region Limit Tests
	/// <summary>
	/// Verifies the per-account data limit: a burst of 30 is served, the next request is 429 with Retry-After, another account is
	/// not affected, and the account endpoint has a bucket of its own.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_BeyondTheBurst_ShouldAnswer429ForThatAccountOnly()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var busy = await harness.SignInAsync(Subject);
		var other = await harness.SignInAsync(OtherSubject);

		var statuses = new List<HttpStatusCode>();
		HttpResponseMessage? last = null;
		for (var request = 0; request < 36; request++)
		{
			last = await GetAsync(harness, "/api/v1/freshness", busy.AccessToken);
			statuses.Add(last.StatusCode);
		}

		statuses.Take(30).Should().AllBeEquivalentTo(HttpStatusCode.OK, "the burst of 30 is served");
		statuses.Skip(30).Should().Contain(HttpStatusCode.TooManyRequests);
		last!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
		last.Headers.RetryAfter.Should().NotBeNull();
		last.Content.Headers.ContentType?.MediaType.Should().Be(ProblemMediaType);
		(await GetAsync(harness, "/api/v1/freshness", other.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);
		(await harness.GetMeAsync(busy.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK, "the data limit is not the account limit");
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Gets the route of the zones inside the box the sample rows lie in.
	/// </summary>
	private static string ZonesRoute => "/api/v1/zones?bbox=" + ParkingDataSeeder.Box;

	/// <summary>
	/// Gets every data route with a valid query.
	/// </summary>
	public static TheoryData<string> DataRoutes
	{
		get
		{
			var routes = new TheoryData<string>();
			foreach (var route in DataRouteList)
			{
				routes.Add(route);
			}

			return routes;
		}
	}

	/// <summary>
	/// Gets every data route and the freshness report.
	/// </summary>
	public static TheoryData<string> AllRoutes
	{
		get
		{
			var routes = new TheoryData<string>();
			foreach (var route in DataRouteList)
			{
				routes.Add(route);
			}

			routes.Add("/api/v1/freshness");
			return routes;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks a 413 box-too-large answer: a problem with its type, not cached, that does not repeat the box.
	/// </summary>
	/// <param name="response">The response.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	private static async Task AssertBoxTooLargeAsync(HttpResponseMessage response)
	{
		var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

		response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
		response.Content.Headers.ContentType!.MediaType.Should().Be(ProblemMediaType);
		response.Headers.CacheControl!.NoStore.Should().BeTrue();
		response.Headers.ETag.Should().BeNull();
		using var document = JsonDocument.Parse(body);
		document.RootElement.GetProperty("type").GetString().Should().Be("box-too-large");
		body.Should().NotContain(ParkingDataSeeder.Box);
	}

	/// <summary>
	/// Sends a GET with a bearer token and an optional If-None-Match.
	/// </summary>
	/// <param name="harness">The harness that holds the client.</param>
	/// <param name="route">The route with its query.</param>
	/// <param name="accessToken">The access token; <see langword="null"/> for none.</param>
	/// <param name="ifNoneMatch">The raw If-None-Match value; <see langword="null"/> for none.</param>
	/// <param name="language">The Accept-Language value; <see langword="null"/> for none.</param>
	/// <returns>The answer.</returns>
	private static async Task<HttpResponseMessage> GetAsync(SignInHarness harness, string route, string? accessToken, string? ifNoneMatch = null, string? language = null)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, route);
		if (language is not null)
		{
			request.Headers.AcceptLanguage.ParseAdd(language);
		}

		if (accessToken is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		}

		if (ifNoneMatch is not null)
		{
			_ = request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
		}

		return await harness.Client.SendAsync(request).ConfigureAwait(false);
	}

	/// <summary>
	/// Moves the verification of every published dataset back to an age, as time passing without a successful refresh would.
	/// </summary>
	/// <param name="harness">The harness that holds the database.</param>
	/// <param name="age">The age to give them.</param>
	/// <returns>A task that completes when the datasets are updated.</returns>
	private static async Task AgeDatasetsAsync(SignInHarness harness, TimeSpan age)
	{
		using var context = harness.OpenContext();
		_ = await context.Database.ExecuteSqlAsync($"UPDATE published_datasets SET \"VerifiedAtUtc\" = now() - {age}").ConfigureAwait(false);
	}

	/// <summary>
	/// Finds the entry of a source in a freshness report.
	/// </summary>
	/// <param name="entries">The entries.</param>
	/// <param name="source">The source name.</param>
	/// <returns>The only entry of the source.</returns>
	private static JsonElement EntryOf(List<JsonElement> entries, string source)
	{
		return entries.Single(entry => string.Equals(entry.GetProperty("source").GetString(), source, StringComparison.Ordinal));
	}

	/// <summary>
	/// Reads the body of an answer as JSON.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <returns>The document; the caller disposes it.</returns>
	private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response)
	{
		return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
	}
	#endregion
}
