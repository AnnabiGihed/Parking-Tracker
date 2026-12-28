using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.PublishedDecisions;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.Parity;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the answer for the second person of a car (ADR-0058) over the real API and database, on published
///              data of a recorded scenario.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CarAnswerEndpointTests
{
	#region Constants
	/// <summary>
	/// The route of the answer.
	/// </summary>
	private const string AnswerRoute = "/api/v1/me/parking-session/answer";

	/// <summary>
	/// The number of the owner's card.
	/// </summary>
	private const string CardNumber = "SECRET-4711";

	/// <summary>
	/// The plate on the owner's card.
	/// </summary>
	private const string Plate = "9-ZZZ-999";

	/// <summary>
	/// The last day of the owner's card.
	/// </summary>
	private const string LastDay = "2031-07-19";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarAnswerEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CarAnswerEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that the member gets a verdict made with the owner's card from the published data, never cached, holding nothing of
	/// the card, and that nobody else gets one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Answer_Member_ShouldGetAVerdictAndNothingOfTheCard()
	{
		var scenario = ParityScenario.NamesOfKind("decide").Select(row => ParityScenario.Load((string)row[0])).First(found => string.Equals(found.Expected.GetProperty("status").GetString(), "pay", StringComparison.Ordinal) && string.Equals(found.Card?.Municipality, "bruxelles", StringComparison.Ordinal));
		await using var harness = await StartAsync();
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await ReferenceDataPublisher.PublishAsync(seeder, DateTimeOffset.UtcNow);
			await ParityFixturePublisher.PublishAsync(seeder, ParityFixtureLoader.Load(scenario), DateTimeOffset.UtcNow);
		}

		var (owner, member) = await ShareAsync(harness);
		var card = new CardDocument(scenario.Card.Municipality, scenario.Card.Sector, new DateOnly(2026, 1, 1), new DateOnly(2031, 7, 19), [], [], [], CardNumber, Plate);
		await SendAsync(harness, HttpMethod.Put, "/api/v1/me/card", owner, card);
		var noCar = await SendAsync(harness, HttpMethod.Get, AnswerRoute, member);
		await ParkAsync(harness, owner, scenario.Point);

		var answer = await SendAsync(harness, HttpMethod.Get, AnswerRoute, member);
		var text = await answer.Content.ReadAsStringAsync();
		var own = await SendAsync(harness, HttpMethod.Get, AnswerRoute, owner);

		noCar.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await noCar.Content.ReadAsStringAsync()).Should().Contain("ParkingSession.NotFound");
		answer.StatusCode.Should().Be(HttpStatusCode.OK, text);
		answer.Headers.CacheControl!.NoStore.Should().BeTrue();
		JsonElement.Parse(text).EnumerateObject().Select(property => property.Name).Should().Equal("parkedAt", "decidedAt", "verdict", "paidHoursVerdict", "rule", "cautions");
		text.Should().NotContain(CardNumber).And.NotContain(Plate).And.NotContain(LastDay).And.NotContain("reason");
		var response = JsonSerializer.Deserialize<CarAnswerResponse>(text, JsonSerializerOptions.Web)!;
		response.Verdict.Should().BeOneOf("Pay", "FreeNow");
		response.Rule.Should().NotBeNull();
		own.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await own.Content.ReadAsStringAsync()).Should().Contain("CarShare.NotMember");
	}

	/// <summary>
	/// Verifies that without published data the member is told to try again, never that the car may stand there.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Answer_WithoutPublishedData_ShouldAnswer503()
	{
		await using var harness = await StartAsync();
		var (owner, member) = await ShareAsync(harness);
		await SendAsync(harness, HttpMethod.Put, "/api/v1/me/card", owner, new CardDocument("bruxelles", "louise", new DateOnly(2026, 1, 1), new DateOnly(2031, 7, 19), [], [], [], null, null));
		await ParkAsync(harness, owner, new GeoPoint(50.83, 4.36));

		var answer = await SendAsync(harness, HttpMethod.Get, AnswerRoute, member);

		answer.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		(await answer.Content.ReadAsStringAsync()).Should().Contain("CarShare.AnswerUnavailable").And.NotContain("Free");
	}

	/// <summary>
	/// Verifies that an owner without a card, with an expired one and with one that cannot be read give the same answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Answer_NoExpiredOrUnreadableCard_ShouldNotSayWhich()
	{
		await using var harness = await StartAsync();
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await ReferenceDataPublisher.PublishAsync(seeder, DateTimeOffset.UtcNow);
		}

		var (owner, member) = await ShareAsync(harness);
		await ParkAsync(harness, owner, new GeoPoint(50.83, 4.36));

		var none = await AnswerAsync(harness, member);
		await SendAsync(harness, HttpMethod.Put, "/api/v1/me/card", owner, new CardDocument("bruxelles", "louise", new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1), [], [], [], null, null));
		var expired = await AnswerAsync(harness, member);
		using (var context = harness.OpenContext())
		{
			(await context.Database.ExecuteSqlAsync($"UPDATE account_cards SET \"Payload\" = set_byte(\"Payload\", 0, (get_byte(\"Payload\", 0) + 1) % 256)")).Should().Be(1);
		}

		var unreadable = await AnswerAsync(harness, member);

		none.Verdict.Should().Be("Pay");
		none.Rule.Should().BeNull();
		expired.Should().BeEquivalentTo(none, options => options.Excluding(answer => answer.DecidedAt));
		unreadable.Should().BeEquivalentTo(none, options => options.Excluding(answer => answer.DecidedAt));
	}

	/// <summary>
	/// Verifies that switched off the answer is for nobody and the engine is not the real one, which is registered only when on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Answer_SwitchedOff_ShouldAnswerNotMemberWithoutTheEngine()
	{
		await using var off = await SignInHarness.StartAsync(server);
		await using var on = await StartAsync();
		var driver = (await off.SignInAsync("driver")).AccessToken;

		var answer = await SendAsync(off, HttpMethod.Get, AnswerRoute, driver);

		answer.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await answer.Content.ReadAsStringAsync()).Should().Contain("CarShare.NotMember");
		using var offScope = off.Factory.Services.CreateScope();
		using var onScope = on.Factory.Services.CreateScope();
		offScope.ServiceProvider.GetRequiredService<IPublishedDecisionEngine>().Should().BeOfType<UnavailableDecisionEngine>();
		onScope.ServiceProvider.GetRequiredService<IPublishedDecisionEngine>().Should().BeOfType<PublishedDecisionEngine>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the API with sharing on.
	/// </summary>
	/// <returns>The harness.</returns>
	private Task<SignInHarness> StartAsync()
	{
		return SignInHarness.StartAsync(server, settings: new Dictionary<string, string?>(StringComparer.Ordinal) { ["CarSharing:Enabled"] = "true" });
	}

	/// <summary>
	/// Signs in two accounts and lets the second join the first one's car.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The access tokens of the owner and the member.</returns>
	private static async Task<(string Owner, string Member)> ShareAsync(SignInHarness harness)
	{
		var owner = (await harness.SignInAsync("owner").ConfigureAwait(false)).AccessToken;
		var member = (await harness.SignInAsync("member").ConfigureAwait(false)).AccessToken;
		var made = await SendAsync(harness, HttpMethod.Post, "/api/v1/me/car-share/code", owner).ConfigureAwait(false);
		var code = (await made.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CarShareCodeResponse>().ConfigureAwait(false))!.Code;
		_ = (await SendAsync(harness, HttpMethod.Post, "/api/v1/me/car-share/join", member, new JoinCarShareRequest(code)).ConfigureAwait(false)).EnsureSuccessStatusCode();
		return (owner, member);
	}

	/// <summary>
	/// Parks the owner's car.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The owner.</param>
	/// <param name="point">Where.</param>
	/// <returns>A task that completes when it is parked.</returns>
	private static async Task ParkAsync(SignInHarness harness, string accessToken, GeoPoint point)
	{
		var car = new ParkingSessionDocument(DateTimeOffset.UtcNow.AddMinutes(-1), point.Latitude, point.Longitude, null, null, null, null, true);
		_ = (await SendAsync(harness, HttpMethod.Put, "/api/v1/me/parking-session", accessToken, car).ConfigureAwait(false)).EnsureSuccessStatusCode();
	}

	/// <summary>
	/// Reads the answer.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The member.</param>
	/// <returns>The answer.</returns>
	private static async Task<CarAnswerResponse> AnswerAsync(SignInHarness harness, string accessToken)
	{
		var answer = (await SendAsync(harness, HttpMethod.Get, AnswerRoute, accessToken).ConfigureAwait(false)).EnsureSuccessStatusCode();
		return (await answer.Content.ReadFromJsonAsync<CarAnswerResponse>().ConfigureAwait(false))!;
	}

	/// <summary>
	/// Sends one request; a <c>PUT</c> creates.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The method.</param>
	/// <param name="route">The route.</param>
	/// <param name="accessToken">The account.</param>
	/// <param name="body">The body, or <see langword="null"/>.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string route, string accessToken, object? body = null)
	{
		var request = new HttpRequestMessage(method, route);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		if (body is not null)
		{
			request.Content = JsonContent.Create(body, body.GetType());
		}

		if (method == HttpMethod.Put)
		{
			_ = request.Headers.TryAddWithoutValidation("If-None-Match", "*");
		}

		return harness.Client.SendAsync(request);
	}
	#endregion
}
