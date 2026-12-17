using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.ApiService.Features.AccountResources;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the account resources of ADR-0043 on the real API composition and a real PostGIS server: the card, the
///              places, the parking session and its timer with their conditional writes (428, 400, 412, the strong <c>ETag</c> and the 304),
///              the move of the old profile into the card, the places and the vehicle (lazy and by the maintenance pass; the old route
///              is gone), the clean-up of the forgotten sessions, the payload at rest, and the erasure.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AccountResourceEndpointTests
{
	#region Constants
	/// <summary>
	/// The route of the card.
	/// </summary>
	private const string CardRoute = "/api/v1/me/card";

	/// <summary>
	/// The route of the places.
	/// </summary>
	private const string PlacesRoute = "/api/v1/me/places";

	/// <summary>
	/// The route of the parking session.
	/// </summary>
	private const string SessionRoute = "/api/v1/me/parking-session";

	/// <summary>
	/// The route of the vehicle.
	/// </summary>
	private const string VehicleRoute = "/api/v1/me/vehicle";

	/// <summary>
	/// The route of the profile document, which no longer exists.
	/// </summary>
	private const string RemovedProfileRoute = "/api/v1/me/profile";

	/// <summary>
	/// The Google subject of the tests.
	/// </summary>
	private const string Subject = "google-subject-resources";

	/// <summary>
	/// The Google subject of a second user.
	/// </summary>
	private const string OtherSubject = "google-subject-resources-other";

	/// <summary>
	/// A card number that must never appear in the stored payload.
	/// </summary>
	private const string SecretNumber = "SECRET-CARD-9917";

	/// <summary>
	/// A label that must never appear in the stored payload.
	/// </summary>
	private const string SecretLabel = "Secret Hideout";

	/// <summary>
	/// The media type of a problem document.
	/// </summary>
	private const string ProblemMediaType = "application/problem+json";

	/// <summary>
	/// The number of days after which the clean-up acts, plus a margin.
	/// </summary>
	private const int StaleDays = 40;
	#endregion

	#region Static Instances
	/// <summary>
	/// The moment of the sections, a little in the past so the server accepts it at any clock.
	/// </summary>
	private static readonly DateTimeOffset Moment = DateTimeOffset.UtcNow.AddHours(-1);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountResourceEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AccountResourceEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Access Tests
	/// <summary>
	/// Verifies that every route answers 401 without an access token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Routes_WithoutAccessToken_ShouldAnswer401()
	{
		await using var harness = await SignInHarness.StartAsync(server);

		foreach (var (method, route) in new[] { (HttpMethod.Get, CardRoute), (HttpMethod.Get, PlacesRoute), (HttpMethod.Get, SessionRoute), (HttpMethod.Delete, CardRoute), (HttpMethod.Delete, SessionRoute + "/timer") })
		{
			(await SendAsync(harness, method, route, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, route);
		}

		(await SendAsync(harness, HttpMethod.Put, PlacesRoute + "/home", null, Place("Home"), IfMatch("\"0\""))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}
	#endregion

	#region Card Tests
	/// <summary>
	/// Verifies the life of a card: absent, create, read with its ETag, 304, replace, stale write, delete and absent again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Card_CreateReadReplaceAndDelete_ShouldFollowTheRevisions()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		(await SendAsync(harness, HttpMethod.Get, CardRoute, token)).StatusCode.Should().Be(HttpStatusCode.NotFound);

		var created = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), CreateOnly);
		var read = await SendAsync(harness, HttpMethod.Get, CardRoute, token);
		var notModified = await SendAsync(harness, HttpMethod.Get, CardRoute, token, configure: request => request.Headers.TryAddWithoutValidation("If-None-Match", "\"1\""));
		var replaced = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card() with { Sector = "B" }, IfMatch("\"1\""));
		var stale = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), IfMatch("\"1\""));
		var recreate = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), CreateOnly);
		var deleted = await SendAsync(harness, HttpMethod.Delete, CardRoute, token, configure: IfMatch("\"2\""));
		var gone = await SendAsync(harness, HttpMethod.Get, CardRoute, token);

		created.StatusCode.Should().Be(HttpStatusCode.OK);
		created.Headers.ETag!.Tag.Should().Be("\"1\"");
		read.Headers.ETag!.Tag.Should().Be("\"1\"");
		(await read.Content.ReadFromJsonAsync<CardDocument>()).Should().BeEquivalentTo(Card());
		notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);
		replaced.Headers.ETag!.Tag.Should().Be("\"2\"");
		(await replaced.Content.ReadFromJsonAsync<ResourceRevisionResponse>())!.Revision.Should().Be(2);
		stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
		recreate.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
		deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
		gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
	}

	/// <summary>
	/// Verifies that a write without a precondition is 428, a malformed one is 400, an invalid card is 400 and a delete without If-Match is 428.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Card_WithMissingMalformedOrInvalidInput_ShouldRefuse()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;

		var missing = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card());
		var malformed = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), IfMatch("\"0\""));
		var invalid = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card() with { Municipality = string.Empty }, CreateOnly);
		var deleteWithout = await SendAsync(harness, HttpMethod.Delete, CardRoute, token);

		missing.StatusCode.Should().Be((HttpStatusCode)428);
		missing.Content.Headers.ContentType?.MediaType.Should().Be(ProblemMediaType);
		malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		deleteWithout.StatusCode.Should().Be((HttpStatusCode)428);
		await using var context = harness.OpenContext();
		(await context.Set<AccountCard>().CountAsync()).Should().Be(0);
	}

	/// <summary>
	/// Verifies that the card is stored encrypted and that another account does not see it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Card_AtRestAndAcrossAccounts_ShouldBeEncryptedAndPrivate()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var mine = (await harness.SignInAsync(Subject)).AccessToken;
		var other = (await harness.SignInAsync(OtherSubject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, CardRoute, mine, Card(), CreateOnly)).EnsureSuccessStatusCode();

		var otherRead = await SendAsync(harness, HttpMethod.Get, CardRoute, other);

		otherRead.StatusCode.Should().Be(HttpStatusCode.NotFound);
		await using var context = harness.OpenContext();
		var row = await context.Set<AccountCard>().SingleAsync();
		System.Text.Encoding.UTF8.GetString(row.Payload).Should().NotContain(SecretNumber);
		row.Revision.Should().Be(1);
	}
	#endregion

	#region Places Tests
	/// <summary>
	/// Verifies the places: empty at revision 0, home and work, a favourite added, replaced and removed, and the stale and unknown cases.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Places_ChangeOnePlaceAtATime_ShouldKeepTheRest()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		var empty = await SendAsync(harness, HttpMethod.Get, PlacesRoute, token);

		var home = await SendAsync(harness, HttpMethod.Put, PlacesRoute + "/home", token, Place("Home"), IfMatch("\"0\""));
		var staleHome = await SendAsync(harness, HttpMethod.Put, PlacesRoute + "/home", token, Place("Home"), IfMatch("\"0\""));
		var work = await SendAsync(harness, HttpMethod.Put, PlacesRoute + "/work", token, Place("Work"), IfMatch("\"1\""));
		var added = await SendAsync(harness, HttpMethod.Post, PlacesRoute + "/favourites", token, Place("Gym"), IfMatch("\"2\""));
		var created = (await added.Content.ReadFromJsonAsync<FavouriteCreatedResponse>())!;
		var replaced = await SendAsync(harness, HttpMethod.Put, PlacesRoute + "/favourites/" + created.Id, token, Place("Pool"), IfMatch("\"3\""));
		var unknown = await SendAsync(harness, HttpMethod.Delete, PlacesRoute + "/favourites/" + Guid.NewGuid(), token, configure: IfMatch("\"4\""));
		var removedHome = await SendAsync(harness, HttpMethod.Delete, PlacesRoute + "/home", token, configure: IfMatch("\"4\""));
		var read = await SendAsync(harness, HttpMethod.Get, PlacesRoute, token);

		empty.Headers.ETag!.Tag.Should().Be("\"0\"");
		(await empty.Content.ReadFromJsonAsync<PlacesDocument>())!.Favourites.Should().BeEmpty();
		home.Headers.ETag!.Tag.Should().Be("\"1\"");
		staleHome.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
		work.StatusCode.Should().Be(HttpStatusCode.OK);
		added.StatusCode.Should().Be(HttpStatusCode.Created);
		created.Revision.Should().Be(3);
		replaced.StatusCode.Should().Be(HttpStatusCode.OK);
		unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
		removedHome.StatusCode.Should().Be(HttpStatusCode.OK);
		var places = (await read.Content.ReadFromJsonAsync<PlacesDocument>())!;
		places.Home.Should().BeNull();
		places.Work!.Label.Should().Be("Work");
		places.Favourites.Should().ContainSingle().Which.Should().Match<FavouriteDocument>(favourite => favourite.Id == created.Id && favourite.Label == "Pool");
	}

	/// <summary>
	/// Verifies that the places are stored encrypted. The limit of 50 favourites is checked on the editor, because 51 writes would meet the
	/// rate limit of the route first.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Places_AtRest_ShouldBeEncrypted()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, PlacesRoute + "/home", token, Place(SecretLabel), IfMatch("\"0\""))).EnsureSuccessStatusCode();

		await using var context = harness.OpenContext();
		var row = await context.Set<AccountPlaces>().SingleAsync();
		System.Text.Encoding.UTF8.GetString(row.Payload).Should().NotContain(SecretLabel);
	}
	#endregion

	#region Parking Session Tests
	/// <summary>
	/// Verifies the parking session: create, read, timer set and stopped, a timer that ends before the parking moment, and the end of the session.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkingSession_WithATimer_ShouldFollowTheRevisions()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		(await SendAsync(harness, HttpMethod.Get, SessionRoute, token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await SendAsync(harness, HttpMethod.Put, SessionRoute + "/timer", token, new TimerDocument(DateTimeOffset.UtcNow.AddHours(1), 60), IfMatch("\"1\""))).StatusCode.Should().Be(HttpStatusCode.NotFound);

		var created = await SendAsync(harness, HttpMethod.Put, SessionRoute, token, Session(), CreateOnly);
		var started = await SendAsync(harness, HttpMethod.Put, SessionRoute + "/timer", token, new TimerDocument(Moment.AddHours(2), 120), IfMatch("\"1\""));
		var tooEarly = await SendAsync(harness, HttpMethod.Put, SessionRoute + "/timer", token, new TimerDocument(Moment.AddMinutes(-5), 30), IfMatch("\"2\""));
		var read = await SendAsync(harness, HttpMethod.Get, SessionRoute, token);
		var stopped = await SendAsync(harness, HttpMethod.Delete, SessionRoute + "/timer", token, configure: IfMatch("\"2\""));
		var ended = await SendAsync(harness, HttpMethod.Delete, SessionRoute, token, configure: IfMatch("\"3\""));

		created.Headers.ETag!.Tag.Should().Be("\"1\"");
		started.Headers.ETag!.Tag.Should().Be("\"2\"");
		tooEarly.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var session = (await read.Content.ReadFromJsonAsync<ParkingSessionDocument>())!;
		session.Timer!.Minutes.Should().Be(120);
		session.Decision!.Verdict.Should().Be("Free");
		stopped.Headers.ETag!.Tag.Should().Be("\"3\"");
		ended.StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await SendAsync(harness, HttpMethod.Get, SessionRoute, token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
	}

	/// <summary>
	/// Verifies that a decision with a verdict that does not exist is refused, so no sentence or free text is stored in its place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkingSession_WithAnUnknownVerdict_ShouldAnswer400()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;

		var response = await SendAsync(harness, HttpMethod.Put, SessionRoute, token, Session() with { Decision = new DecisionCodeDocument("You may park here", "Free", []) }, CreateOnly);

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}
	#endregion

	#region Split Tests
	/// <summary>
	/// Verifies the lazy split: the first read of the card moves the profile (card, places and vehicle each into its own row, the payload
	/// emptied), and the old profile route no longer exists.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Split_OnTheFirstReadOfTheCard_ShouldMoveTheProfileAndFindNoOldRoute()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));

		var card = await SendAsync(harness, HttpMethod.Get, CardRoute, token);
		var places = await SendAsync(harness, HttpMethod.Get, PlacesRoute, token);
		var vehicle = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);
		var oldWrite = await SendAsync(harness, HttpMethod.Put, RemovedProfileRoute, token, Profile(), IfMatch("\"1\""));
		var oldRead = await SendAsync(harness, HttpMethod.Get, RemovedProfileRoute, token);

		card.StatusCode.Should().Be(HttpStatusCode.OK);
		(await card.Content.ReadFromJsonAsync<CardDocument>())!.Number.Should().Be(SecretNumber);
		(await places.Content.ReadFromJsonAsync<PlacesDocument>())!.Home!.Label.Should().Be("Home");
		vehicle.StatusCode.Should().Be(HttpStatusCode.OK);
		vehicle.Headers.ETag!.Tag.Should().Be("\"2\"");
		(await vehicle.Content.ReadFromJsonAsync<ProfileVehicleSection>()).Should().BeEquivalentTo(Vehicle());
		oldWrite.StatusCode.Should().Be(HttpStatusCode.NotFound);
		oldRead.StatusCode.Should().Be(HttpStatusCode.NotFound);
		await using var context = harness.OpenContext();
		var profile = await context.Set<AccountProfile>().SingleAsync();
		profile.IsMoved.Should().BeTrue();
		profile.HasPayload.Should().BeFalse();
		(await context.Set<AccountVehicle>().CountAsync()).Should().Be(1);
	}

	/// <summary>
	/// Verifies the eager move: the maintenance pass moves the profiles of accounts that never opened the new routes (card, places and
	/// vehicle, payload emptied), and a second pass changes nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Maintenance_WithAnUnsplitProfile_ShouldMoveItOnce()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));
		var runner = harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>();

		await runner.RunOnceAsync(CancellationToken.None);
		long cardRevisionAfterFirstPass;
		await using (var context = harness.OpenContext())
		{
			var profile = await context.Set<AccountProfile>().SingleAsync();
			profile.IsMoved.Should().BeTrue();
			profile.HasPayload.Should().BeFalse();
			cardRevisionAfterFirstPass = (await context.Set<AccountCard>().SingleAsync()).Revision;
			(await context.Set<AccountVehicle>().SingleAsync()).Revision.Should().Be(2);
		}

		await runner.RunOnceAsync(CancellationToken.None);

		await using var again = harness.OpenContext();
		(await again.Set<AccountCard>().SingleAsync()).Revision.Should().Be(cardRevisionAfterFirstPass);
		(await again.Set<AccountPlaces>().CountAsync()).Should().Be(1);
		(await again.Set<AccountVehicle>().SingleAsync()).Revision.Should().Be(2);
	}

	/// <summary>
	/// Verifies that a profile that needs a split again (an old app wrote it after the split) is split by the next pass.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Maintenance_AfterTheProfileWasWrittenAgain_ShouldSplitAgain()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile());
		var runner = harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>();
		await runner.RunOnceAsync(CancellationToken.None);
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlRawAsync("UPDATE account_profiles SET \"MovedRevision\" = 0");
		}

		await runner.RunOnceAsync(CancellationToken.None);

		await using var after = harness.OpenContext();
		var profile = await after.Set<AccountProfile>().SingleAsync();
		profile.NeedsSplit.Should().BeFalse();
	}
	#endregion

	#region Clean-Up Tests
	/// <summary>
	/// Verifies the pass: the vehicle of a profile is copied into <c>account_vehicles</c> and the payload of every profile is emptied (one
	/// without a vehicle gets no row), the card and the places are split, a session that was not written for 30 days is cleared, and a
	/// recent one stays.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Maintenance_WithProfilesAndOldSessions_ShouldCopyTheVehicleAndCleanTheSessions()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var withVehicle = (await harness.SignInAsync(Subject)).AccessToken;
		var withoutVehicle = (await harness.SignInAsync(OtherSubject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, withVehicle, Profile(Vehicle()));
		await LegacyProfileSeeder.SeedAsync(harness, withoutVehicle, Profile(null));
		_ = (await SendAsync(harness, HttpMethod.Put, SessionRoute, withVehicle, Session(), CreateOnly)).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, SessionRoute, withoutVehicle, Session(), CreateOnly)).EnsureSuccessStatusCode();
		var staleDay = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-StaleDays);
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlAsync($"UPDATE account_parking_sessions SET \"UpdatedOn\" = {staleDay} WHERE \"Id\" = (SELECT \"Id\" FROM account_parking_sessions ORDER BY \"Id\" LIMIT 1)");
		}

		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);

		var read = await SendAsync(harness, HttpMethod.Get, VehicleRoute, withVehicle);
		read.StatusCode.Should().Be(HttpStatusCode.OK);
		(await read.Content.ReadFromJsonAsync<ProfileVehicleSection>()).Should().BeEquivalentTo(Vehicle());
		(await SendAsync(harness, HttpMethod.Get, VehicleRoute, withoutVehicle)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		await using var after = harness.OpenContext();
		(await after.Set<AccountProfile>().CountAsync(profile => profile.Payload.Length > 0)).Should().Be(0, "every payload is copied, then emptied");
		(await after.Set<AccountVehicle>().CountAsync()).Should().Be(1);
		(await after.Set<AccountCard>().CountAsync()).Should().Be(2);
		(await after.Set<AccountParkingSession>().CountAsync(session => session.Payload.Length > 0)).Should().Be(1, "the stale session stays only as a tombstone");
	}
	#endregion

	#region Erasure Tests
	/// <summary>
	/// Verifies that deleting the account removes its card, places, vehicle and parking session.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Erase_ShouldRemoveEveryAccountResource()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), CreateOnly)).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, PlacesRoute + "/home", token, Place("Home"), IfMatch("\"0\""))).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, SessionRoute, token, Session(), CreateOnly)).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly)).EnsureSuccessStatusCode();

		var response = await harness.DeleteAccountAsync(token);

		response.StatusCode.Should().Be(HttpStatusCode.NoContent);
		await using var context = harness.OpenContext();
		(await context.Set<AccountCard>().CountAsync()).Should().Be(0);
		(await context.Set<AccountPlaces>().CountAsync()).Should().Be(0);
		(await context.Set<AccountVehicle>().CountAsync()).Should().Be(0);
		(await context.Set<AccountParkingSession>().CountAsync()).Should().Be(0);
	}

	/// <summary>
	/// Verifies that deleting the account also removes a vehicle that was deleted before (its tombstone) and the old profile row that
	/// the move has not dropped yet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Erase_WithATombstoneAndAnOldProfile_ShouldRemoveThemToo()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly)).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Delete, VehicleRoute, token, configure: IfMatch("\"1\""))).EnsureSuccessStatusCode();
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile());
		await using (var before = harness.OpenContext())
		{
			(await before.Set<AccountVehicle>().SingleAsync()).HasPayload.Should().BeFalse("a deleted vehicle stays as a tombstone");
		}

		var response = await harness.DeleteAccountAsync(token);

		response.StatusCode.Should().Be(HttpStatusCode.NoContent);
		await using var context = harness.OpenContext();
		(await context.Set<AccountVehicle>().CountAsync()).Should().Be(0);
		(await context.Set<AccountProfile>().CountAsync()).Should().Be(0);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a valid card whose number must never appear at rest.
	/// </summary>
	/// <returns>The card.</returns>
	private static CardDocument Card()
	{
		return new CardDocument("Bruxelles", "A", new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), ["T1"], ["M1"], ["Lim1"], SecretNumber, "1-ABC-123");
	}

	/// <summary>
	/// Builds a valid place inside the region.
	/// </summary>
	/// <param name="label">The label.</param>
	/// <returns>The place.</returns>
	private static PlaceDocument Place(string label)
	{
		return new PlaceDocument(label, 50.8467, 4.3525, "Rue de la Loi 16");
	}

	/// <summary>
	/// Builds a valid parking session with a decision.
	/// </summary>
	/// <returns>The session.</returns>
	private static ParkingSessionDocument Session()
	{
		return new ParkingSessionDocument(Moment, 50.8467, 4.3525, 12.5, null, new DecisionCodeDocument("Free", "FreeWithCard", [new ReasonArgumentDocument("Hours", "2")]), null);
	}

	/// <summary>
	/// Builds a vehicle section.
	/// </summary>
	/// <returns>The vehicle.</returns>
	private static ProfileVehicleSection Vehicle()
	{
		return new ProfileVehicleSection("renault", "Zoe", 2021, "Electric", "Unknown", ["Type2", "Ccs"], 52.0, 300, "1-ABC-123", Moment);
	}

	/// <summary>
	/// Builds an old profile with a card and a home.
	/// </summary>
	/// <param name="vehicle">The vehicle section; <see langword="null"/> for none.</param>
	/// <returns>The profile.</returns>
	private static ProfileDocument Profile(ProfileVehicleSection? vehicle = null)
	{
		return new ProfileDocument(
			ProfileDocument.SupportedSchemaVersion,
			new ProfilePlaceSection("Home", 50.8467, 4.3525, "Rue de la Loi 16", Moment),
			null,
			new ProfileFavouritesSection(Moment, []),
			vehicle,
			new ProfileCardSection("Bruxelles", "A1", new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), ["T1"], ["M1"], ["Lim1"], SecretNumber, "1-ABC-123", Moment));
	}

	/// <summary>
	/// Adds the header that asks to create.
	/// </summary>
	/// <param name="request">The request.</param>
	private static void CreateOnly(HttpRequestMessage request)
	{
		request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
	}

	/// <summary>
	/// Builds the change that adds an If-Match header.
	/// </summary>
	/// <param name="tag">The entity tag with its quotes.</param>
	/// <returns>The change to a request.</returns>
	private static Action<HttpRequestMessage> IfMatch(string tag)
	{
		return request => request.Headers.IfMatch.Add(new EntityTagHeaderValue(tag));
	}

	/// <summary>
	/// Sends a request.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The HTTP method.</param>
	/// <param name="route">The route.</param>
	/// <param name="accessToken">The access token; <see langword="null"/> for none.</param>
	/// <param name="body">The body of a write; <see langword="null"/> for none.</param>
	/// <param name="configure">Changes the request, for example to add a header.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string route, string? accessToken, object? body = null, Action<HttpRequestMessage>? configure = null)
	{
		var request = new HttpRequestMessage(method, route);
		if (accessToken is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		}

		if (body is not null)
		{
			request.Content = JsonContent.Create(body, body.GetType());
		}

		configure?.Invoke(request);
		return harness.Client.SendAsync(request);
	}
	#endregion
}
