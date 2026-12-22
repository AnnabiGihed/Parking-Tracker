using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of <c>GET /api/v1/vehicle-catalogue/makes/{makeCode}/models</c> (ADR-0048) on the real host and a real
///              PostGIS server: the models of a make, most registered first, without the registrations; the strong entity tag that
///              changes with the published snapshot and the make; the 304 for a matching tag; <c>private, max-age=3600</c>; an empty
///              list for a well-formed code with no model and for models never published; the 400 for a malformed code; and the
///              401 without a token.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class VehicleModelsEndpointTests
{
	#region Constants
	/// <summary>
	/// The account that signs in.
	/// </summary>
	private const string Subject = "google-subject-vehicle-models";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleModelsEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public VehicleModelsEndpointTests(PostgisServer server)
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

		var response = await GetAsync(harness, "tesla", null, null);

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		response.Headers.ETag.Should().BeNull();
	}

	/// <summary>
	/// Verifies the body (names, years, no registrations, the most registered first), the strong entity tag, the hour of cache and the
	/// moment of the check.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ForAMakeWithModels_ShouldAnswerTheModelsMostRegisteredFirst()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		var verified = DateTimeOffset.UtcNow.AddDays(-3);
		await PublishModelsAsync(seeder, verified, 100);

		var response = await GetAsync(harness, "tesla", device.AccessToken, null);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.ETag!.IsWeak.Should().BeFalse();
		response.Headers.ETag.Tag.Should().MatchRegex("^\"[0-9a-f]{32}-en\"$");
		response.Headers.CacheControl!.Private.Should().BeTrue();
		response.Headers.CacheControl.MaxAge.Should().Be(TimeSpan.FromHours(1));
		using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var models = body.RootElement.GetProperty("models").EnumerateArray().ToList();
		models.Select(model => model.GetProperty("name").GetString()).Should().Equal("MODEL Y", "MODEL 3", "ROADSTER");
		models[0].GetProperty("firstYear").GetInt32().Should().Be(2020);
		models[0].GetProperty("lastYear").GetInt32().Should().Be(2026);
		models[2].GetProperty("firstYear").ValueKind.Should().Be(JsonValueKind.Null);
		models[0].TryGetProperty("registrations", out _).Should().BeFalse("the registrations stay on the server");
		body.RootElement.GetProperty("asOf").GetDateTimeOffset().Should().BeCloseTo(verified, TimeSpan.FromSeconds(1));
	}

	/// <summary>
	/// Verifies that another make gets only its own models.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ForAnotherMake_ShouldAnswerOnlyItsModels()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishModelsAsync(seeder, DateTimeOffset.UtcNow.AddHours(-1), 100);

		var response = await GetAsync(harness, "dacia", device.AccessToken, null);

		using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		body.RootElement.GetProperty("models").EnumerateArray().Select(model => model.GetProperty("name").GetString()).Should().Equal("SANDERO");
	}

	/// <summary>
	/// Verifies that a well-formed code with no model, such as <c>other</c>, is a 200 with an empty list and the moment of the check.
	/// </summary>
	/// <param name="makeCode">The make code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("other")]
	[InlineData("no-such-make")]
	[InlineData("7")]
	public async Task Get_ForAMakeWithoutModels_ShouldAnswer200WithAnEmptyList(string makeCode)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishModelsAsync(seeder, DateTimeOffset.UtcNow.AddHours(-1), 100);

		var response = await GetAsync(harness, makeCode, device.AccessToken, null);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		body.RootElement.GetProperty("models").EnumerateArray().Should().BeEmpty();
		body.RootElement.GetProperty("asOf").ValueKind.Should().Be(JsonValueKind.String);
	}

	/// <summary>
	/// Verifies that models never published are a 200 with an empty list and a null moment, not an error, and that the tag is stable.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithNothingPublished_ShouldAnswer200WithAnEmptyListAndANullAsOf()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await GetAsync(harness, "tesla", device.AccessToken, null);
		var again = await GetAsync(harness, "tesla", device.AccessToken, response.Headers.ETag!.ToString());

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		body.RootElement.GetProperty("models").EnumerateArray().Should().BeEmpty();
		body.RootElement.GetProperty("asOf").ValueKind.Should().Be(JsonValueKind.Null);
		again.StatusCode.Should().Be(HttpStatusCode.NotModified);
	}

	/// <summary>
	/// Verifies that a code that is not well formed is a 400 problem that names the error code, is never cached and never reaches the data.
	/// </summary>
	/// <param name="makeCode">The make code, already escaped for the address.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("Tesla")]
	[InlineData("tesla-")]
	[InlineData("-tesla")]
	[InlineData("mercedes--benz")]
	[InlineData("mercedes_benz")]
	[InlineData("citro%C3%ABn")]
	[InlineData("tesla%20model")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public async Task Get_ForAMalformedCode_ShouldAnswer400(string makeCode)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await GetAsync(harness, makeCode, device.AccessToken, null);

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		response.Headers.ETag.Should().BeNull();
		using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		problem.RootElement.GetProperty("type").GetString().Should().Be("VehicleMakeCode.Invalid");
		problem.RootElement.GetProperty("detail").GetString().Should().Contain("lower-case letters and digits");
	}

	/// <summary>
	/// Verifies that the entity tag gives a 304 without a body, that a snapshot published again changes it, and that another make has another tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithTheTagOfTheAnswer_ShouldAnswer304UntilTheModelsArePublishedAgain()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		var device = await harness.SignInAsync(Subject);
		await PublishModelsAsync(seeder, DateTimeOffset.UtcNow.AddHours(-2), 100);
		var first = await GetAsync(harness, "tesla", device.AccessToken, null);
		var tag = first.Headers.ETag!.ToString();

		var revalidated = await GetAsync(harness, "tesla", device.AccessToken, tag);
		var other = await GetAsync(harness, "dacia", device.AccessToken, tag);
		await PublishModelsAsync(seeder, DateTimeOffset.UtcNow, 200);
		var afterChange = await GetAsync(harness, "tesla", device.AccessToken, tag);

		revalidated.StatusCode.Should().Be(HttpStatusCode.NotModified);
		revalidated.Headers.ETag!.ToString().Should().Be(tag);
		(await revalidated.Content.ReadAsStringAsync()).Should().BeEmpty();
		other.StatusCode.Should().Be(HttpStatusCode.OK, "the tag of another make never matches");
		other.Headers.ETag!.ToString().Should().NotBe(tag);
		afterChange.StatusCode.Should().Be(HttpStatusCode.OK);
		afterChange.Headers.ETag!.ToString().Should().NotBe(tag);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Publishes the car models of two makes on the region.
	/// </summary>
	/// <param name="seeder">The seeder.</param>
	/// <param name="verifiedAt">When they were verified.</param>
	/// <param name="roadsterRegistrations">The registrations of the roadster, which make the content differ.</param>
	/// <returns>A task that completes when the set is published.</returns>
	private static Task PublishModelsAsync(ParkingDataSeeder seeder, DateTimeOffset verifiedAt, int roadsterRegistrations)
	{
		return seeder.PublishAsync(AreaCode.RegionValue, SourceKind.VehicleModels, verifiedAt, (stager, id) => stager.StageVehicleModelsAsync(
			id,
			Stream(
				new VehicleModelEntry("dacia", "SANDERO", 2008, 2026, 31096),
				new VehicleModelEntry("tesla", "MODEL Y", 2020, 2026, 63446),
				new VehicleModelEntry("tesla", "MODEL 3", 2017, 2026, 66257 - 10_000),
				new VehicleModelEntry("tesla", "ROADSTER", null, null, roadsterRegistrations))));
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
	/// Reads the models of a make.
	/// </summary>
	/// <param name="harness">The signed-in host.</param>
	/// <param name="makeCode">The make code, as it is written in the address.</param>
	/// <param name="accessToken">The access token; <see langword="null"/> for none.</param>
	/// <param name="ifNoneMatch">The raw If-None-Match value; <see langword="null"/> for none.</param>
	/// <returns>The answer.</returns>
	private static async Task<HttpResponseMessage> GetAsync(SignInHarness harness, string makeCode, string? accessToken, string? ifNoneMatch)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/vehicle-catalogue/makes/{makeCode}/models");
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
