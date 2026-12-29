using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of <c>GET /api/v1/reference-data</c> (ADR-0043) on the real host and a real PostGIS server: the four sets
///              in one body with <c>asOf</c> per source, the strong entity tag, the 304 for a matching tag, <c>private, no-cache</c>,
///              the 401 without a token, and the 503 only when a municipality or sector set was never published, never because of age; unpublished
///              vehicle makes are an empty list.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ReferenceDataEndpointTests
{
	#region Constants
	/// <summary>
	/// The route under test.
	/// </summary>
	private const string Route = "/api/v1/reference-data";

	/// <summary>
	/// The account that signs in.
	/// </summary>
	private const string Subject = "google-subject-reference";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReferenceDataEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ReferenceDataEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the endpoint is for signed-in accounts only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithoutAccessToken_ShouldAnswer401()
	{
		await using var harness = await SignInHarness.StartAsync(server);

		var response = await GetAsync(harness, null, null);

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		response.Headers.ETag.Should().BeNull();
	}

	/// <summary>
	/// Verifies that nothing published is the 503 with the stale problem type, and that the answer is never stored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithNothingPublished_ShouldAnswer503Stale()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await GetAsync(harness, device.AccessToken, null);

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		problem.RootElement.GetProperty("type").GetString().Should().Be("parking-data-stale");
		response.Headers.CacheControl?.NoStore.Should().BeTrue();
	}

	/// <summary>
	/// Verifies the body, the strong entity tag and <c>private, no-cache</c> of a published answer, and that a published set stays
	/// answerable however old it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithThePublishedSets_ShouldAnswerFourSetsWithAsOfAndAStrongTag()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var published = DateTimeOffset.UtcNow.AddDays(-400);
		await PublishAllAsync(seeder, published);

		var response = await GetAsync(harness, device.AccessToken, null);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.ETag.Should().NotBeNull();
		response.Headers.ETag.IsWeak.Should().BeFalse();
		response.Headers.ETag.Tag.Should().MatchRegex("^\"[0-9a-f]{32}-en\"$");
		response.Headers.CacheControl!.Private.Should().BeTrue();
		response.Headers.CacheControl.NoCache.Should().BeTrue();
		response.Headers.CacheControl.MaxAge.Should().BeNull();
		using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		body.RootElement.GetProperty("municipalities").EnumerateArray().Should().ContainSingle().Which.GetProperty("id").GetString().Should().Be("ixelles");
		body.RootElement.GetProperty("citySectors").EnumerateArray().Should().ContainSingle().Which.GetProperty("id").GetString().Should().Be("louise");
		body.RootElement.GetProperty("toleranceSectors").EnumerateArray().Should().ContainSingle();
		var makes = body.RootElement.GetProperty("vehicleMakes").EnumerateArray().ToList();
		makes.Select(make => make.GetProperty("code").GetString()).Should().Equal("renault", "tesla");
		makes[0].GetProperty("name").GetString().Should().Be("Renault");
		makes[0].TryGetProperty("aliases", out _).Should().BeFalse("the aliases stay on the server");
		var asOf = body.RootElement.GetProperty("asOf");
		foreach (var source in new[] { "municipalities", "citySectors", "toleranceSectors", "vehicleMakes" })
		{
			asOf.GetProperty(source).GetDateTimeOffset().Should().BeCloseTo(published, TimeSpan.FromSeconds(1), source);
		}
	}

	/// <summary>
	/// Verifies that the entity tag of the answer gives a 304 without a body, and that a set published again changes the tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithTheTagOfTheAnswer_ShouldAnswer304UntilASetIsPublishedAgain()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishAllAsync(seeder, DateTimeOffset.UtcNow.AddHours(-1));
		var first = await GetAsync(harness, device.AccessToken, null);
		var tag = first.Headers.ETag!.ToString();

		var revalidated = await GetAsync(harness, device.AccessToken, tag);
		await PublishCitySectorsAsync(seeder, DateTimeOffset.UtcNow, "louise-edited");
		var afterChange = await GetAsync(harness, device.AccessToken, tag);

		revalidated.StatusCode.Should().Be(HttpStatusCode.NotModified);
		revalidated.Headers.ETag!.ToString().Should().Be(tag);
		revalidated.Headers.CacheControl!.NoCache.Should().BeTrue();
		(await revalidated.Content.ReadAsStringAsync()).Should().BeEmpty();
		afterChange.StatusCode.Should().Be(HttpStatusCode.OK);
		afterChange.Headers.ETag!.ToString().Should().NotBe(tag);
	}

	/// <summary>
	/// Verifies that a vehicle makes set published again changes the entity tag, so a phone that holds the old makes is told.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WhenTheVehicleMakesArePublishedAgain_ShouldChangeTheEntityTag()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishAllAsync(seeder, DateTimeOffset.UtcNow.AddHours(-1));
		var tag = (await GetAsync(harness, device.AccessToken, null)).Headers.ETag!.ToString();

		await PublishVehicleMakesAsync(seeder, DateTimeOffset.UtcNow, "Renault (edited)");
		var afterChange = await GetAsync(harness, device.AccessToken, tag);

		afterChange.StatusCode.Should().Be(HttpStatusCode.OK);
		afterChange.Headers.ETag!.ToString().Should().NotBe(tag);
	}

	/// <summary>
	/// Verifies that vehicle makes never published do not make the answer a 503: the other lists come back, the makes are empty,
	/// <c>asOf.vehicleMakes</c> is null and the tag is stable.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithoutPublishedVehicleMakes_ShouldAnswer200WithEmptyMakesAndANullAsOf()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishSectorSourcesAsync(seeder, DateTimeOffset.UtcNow.AddHours(-1));

		var response = await GetAsync(harness, device.AccessToken, null);
		var again = await GetAsync(harness, device.AccessToken, response.Headers.ETag!.ToString());

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.ETag.IsWeak.Should().BeFalse();
		using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		body.RootElement.GetProperty("municipalities").EnumerateArray().Should().ContainSingle();
		body.RootElement.GetProperty("vehicleMakes").EnumerateArray().Should().BeEmpty();
		body.RootElement.GetProperty("asOf").GetProperty("vehicleMakes").ValueKind.Should().Be(JsonValueKind.Null);
		again.StatusCode.Should().Be(HttpStatusCode.NotModified);
	}

	/// <summary>
	/// Verifies that publishing the vehicle makes after an answer without them changes the entity tag and fills the list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WhenTheVehicleMakesArePublishedLater_ShouldChangeTheEntityTagAndListThem()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishSectorSourcesAsync(seeder, DateTimeOffset.UtcNow.AddHours(-1));
		var tag = (await GetAsync(harness, device.AccessToken, null)).Headers.ETag!.ToString();

		await PublishVehicleMakesAsync(seeder, DateTimeOffset.UtcNow, "Renault");
		var afterChange = await GetAsync(harness, device.AccessToken, tag);

		afterChange.StatusCode.Should().Be(HttpStatusCode.OK);
		afterChange.Headers.ETag!.ToString().Should().NotBe(tag);
		using var body = JsonDocument.Parse(await afterChange.Content.ReadAsStringAsync());
		body.RootElement.GetProperty("vehicleMakes").EnumerateArray().Should().HaveCount(2);
		body.RootElement.GetProperty("asOf").GetProperty("vehicleMakes").ValueKind.Should().Be(JsonValueKind.String);
	}
	#endregion

	#region Low-Emission Zone Tests
	/// <summary>
	/// Verifies that the answer carries no low-emission zone rules while they are unpublished, then the rules and their <c>asOf</c>
	/// under another entity tag once they are.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WhenTheZoneRulesArePublished_ShouldHoldThemAndChangeTheEntityTag()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishAllAsync(seeder, DateTimeOffset.UtcNow.AddHours(-1));
		var before = await GetAsync(harness, device.AccessToken, null);
		var entry = new LowEmissionRuleEntry(new DateOnly(2026, 12, 28), new LowEmissionRule(LowEmissionFuelGroup.Diesel, LowEmissionStep.Euro6, true, new DateOnly(2027, 12, 31)));
		await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.LowEmissionZoneRules, DateTimeOffset.UtcNow, (stager, id) => stager.StageLowEmissionZoneRulesAsync(id, Stream(entry)));

		var after = await GetAsync(harness, device.AccessToken, before.Headers.ETag!.ToString());

		using var without = JsonDocument.Parse(await before.Content.ReadAsStringAsync());
		without.RootElement.GetProperty("lowEmissionZone").ValueKind.Should().Be(JsonValueKind.Null);
		after.StatusCode.Should().Be(HttpStatusCode.OK);
		using var body = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
		var zone = body.RootElement.GetProperty("lowEmissionZone");
		zone.GetProperty("rulesReadOn").GetString().Should().Be("2026-12-28");
		var rule = zone.GetProperty("rules").EnumerateArray().Should().ContainSingle().Which;
		rule.GetProperty("fuelGroup").GetString().Should().Be("Diesel");
		rule.GetProperty("step").GetString().Should().Be("Euro6");
		rule.GetProperty("allowed").GetBoolean().Should().BeTrue();
		rule.GetProperty("lastAllowedDay").GetString().Should().Be("2027-12-31");
		body.RootElement.GetProperty("asOf").GetProperty("lowEmissionZone").ValueKind.Should().Be(JsonValueKind.String);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Publishes the four sets on the region.
	/// </summary>
	/// <param name="seeder">The seeder.</param>
	/// <param name="verifiedAt">When they were verified.</param>
	/// <returns>A task that completes when the sets are published.</returns>
	private static async Task PublishAllAsync(ParkingDataSeeder seeder, DateTimeOffset verifiedAt)
	{
		await PublishSectorSourcesAsync(seeder, verifiedAt).ConfigureAwait(false);
		await PublishVehicleMakesAsync(seeder, verifiedAt, "Renault").ConfigureAwait(false);
	}

	/// <summary>
	/// Publishes the municipalities, the City sectors and the tolerance sectors on the region, but not the vehicle makes.
	/// </summary>
	/// <param name="seeder">The seeder.</param>
	/// <param name="verifiedAt">When they were verified.</param>
	/// <returns>A task that completes when the sets are published.</returns>
	private static async Task PublishSectorSourcesAsync(ParkingDataSeeder seeder, DateTimeOffset verifiedAt)
	{
		var municipality = new Municipality("ixelles", "Ixelles", "Elsene", "IXELLES", MunicipalityKind.Mailles, ["IXEL"], [], null);
		await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.Municipalities, verifiedAt, (stager, id) => stager.StageMunicipalitiesAsync(id, Stream(municipality))).ConfigureAwait(false);
		await PublishCitySectorsAsync(seeder, verifiedAt, "louise").ConfigureAwait(false);
		await seeder.PublishAsync(AreaCode.RegionValue, SourceKind.ToleranceSectors, verifiedAt, (stager, id) => stager.StageToleranceSectorsAsync(id, Stream(Sector("louise")))).ConfigureAwait(false);
	}

	/// <summary>
	/// Publishes a vehicle makes set of two makes on the region.
	/// </summary>
	/// <param name="seeder">The seeder.</param>
	/// <param name="verifiedAt">When it was verified.</param>
	/// <param name="renaultName">The name of the first make, which makes the content differ.</param>
	/// <returns>A task that completes when the set is published.</returns>
	private static Task PublishVehicleMakesAsync(ParkingDataSeeder seeder, DateTimeOffset verifiedAt, string renaultName)
	{
		return seeder.PublishAsync(AreaCode.RegionValue, SourceKind.VehicleMakes, verifiedAt, (stager, id) => stager.StageVehicleMakesAsync(id, Stream(new VehicleMakeEntry("renault", renaultName, ["Renault SA"]), new VehicleMakeEntry("tesla", "Tesla", []))));
	}

	/// <summary>
	/// Publishes a City sectors set of one sector on the region.
	/// </summary>
	/// <param name="seeder">The seeder.</param>
	/// <param name="verifiedAt">When it was verified.</param>
	/// <param name="name">The name of the sector, which makes the content differ.</param>
	/// <returns>A task that completes when the set is published.</returns>
	private static Task PublishCitySectorsAsync(ParkingDataSeeder seeder, DateTimeOffset verifiedAt, string name)
	{
		return seeder.PublishAsync(AreaCode.RegionValue, SourceKind.CitySectors, verifiedAt, (stager, id) => stager.StageCitySectorsAsync(id, Stream(Sector("louise") with { Name = name })));
	}

	/// <summary>
	/// Builds a sector with one street and one document.
	/// </summary>
	/// <param name="id">The identifier.</param>
	/// <returns>The sector.</returns>
	private static SectorDefinition Sector(string id)
	{
		return new SectorDefinition(id, "Louise", "Louiza", "bruxelles", null, [new SourceFingerprint("https://example.test/louise.pdf", null, 10, null, new string('a', 64))], [new SectorStreet("Avenue Louise", "Louizalaan", string.Empty, "2-10", null, true)], []);
	}

	/// <summary>
	/// Streams the items, as an upstream would.
	/// </summary>
	/// <typeparam name="T">The item type.</typeparam>
	/// <param name="items">The items.</param>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<T> Stream<T>(params T[] items)
	{
		foreach (var item in items)
		{
			await Task.Yield();
			yield return item;
		}
	}

	/// <summary>
	/// Reads the reference data.
	/// </summary>
	/// <param name="harness">The signed-in host.</param>
	/// <param name="accessToken">The access token; <see langword="null"/> for none.</param>
	/// <param name="ifNoneMatch">The raw If-None-Match value; <see langword="null"/> for none.</param>
	/// <returns>The answer.</returns>
	private static async Task<HttpResponseMessage> GetAsync(SignInHarness harness, string? accessToken, string? ifNoneMatch)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, Route);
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
	#endregion
}
