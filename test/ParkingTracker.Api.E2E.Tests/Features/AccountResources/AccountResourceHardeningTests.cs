using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.ApiService.Features.AccountResources;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Api.E2E.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of what keeps the account resources of ADR-0043 sound over time: the revisions that never restart after a
///              delete (card, vehicle and parking session), the maintenance that runs on one instance at a time, and the vehicle route
///              that serves <c>account_vehicles</c>.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AccountResourceHardeningTests
{
	#region Constants
	/// <summary>
	/// The route of the card.
	/// </summary>
	private const string CardRoute = "/api/v1/me/card";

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
	private const string Subject = "google-subject-hardening";

	/// <summary>
	/// A make that must never appear in the stored payload.
	/// </summary>
	private const string SecretMake = "secretmake";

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
	/// Initializes a new instance of the <see cref="AccountResourceHardeningTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AccountResourceHardeningTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Revision Tests
	/// <summary>
	/// Verifies that a card that is created again after a delete gets a revision above the deleted one, so an old entity tag never
	/// matches the new card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Card_CreatedAgainAfterADelete_ShouldGetAHigherRevisionThanTheDeletedOne()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), CreateOnly)).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), IfMatch("\"1\""))).EnsureSuccessStatusCode();
		var deleted = await SendAsync(harness, HttpMethod.Delete, CardRoute, token, configure: IfMatch("\"2\""));
		var gone = await SendAsync(harness, HttpMethod.Get, CardRoute, token);

		var again = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), CreateOnly);
		var stale = await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), IfMatch("\"2\""));

		deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
		gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
		again.StatusCode.Should().Be(HttpStatusCode.OK);
		(await again.Content.ReadFromJsonAsync<ResourceRevisionResponse>())!.Revision.Should().Be(4);
		stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
	}

	/// <summary>
	/// Verifies that a parking session that the clean-up cleared keeps its revision, so a session that is created again gets a higher one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkingSession_ClearedByTheCleanUp_ShouldGetAHigherRevisionWhenCreatedAgain()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, SessionRoute, token, Session(), CreateOnly)).EnsureSuccessStatusCode();
		var staleDay = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-StaleDays);
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlAsync($"UPDATE account_parking_sessions SET \"UpdatedOn\" = {staleDay}");
		}

		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);

		var gone = await SendAsync(harness, HttpMethod.Get, SessionRoute, token);
		var again = await SendAsync(harness, HttpMethod.Put, SessionRoute, token, Session(), CreateOnly);
		gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await again.Content.ReadFromJsonAsync<ResourceRevisionResponse>())!.Revision.Should().Be(3);
	}

	#endregion

	#region Maintenance Tests
	/// <summary>
	/// Verifies that a pass does nothing while another instance holds the maintenance lock, and runs once the lock is free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Maintenance_WhileAnotherInstanceHoldsTheLock_ShouldSkipThePass()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, SessionRoute, token, Session(), CreateOnly)).EnsureSuccessStatusCode();
		var staleDay = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-StaleDays);
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlAsync($"UPDATE account_parking_sessions SET \"UpdatedOn\" = {staleDay}");
		}

		var runner = harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>();
		await using var scope = harness.Factory.Services.CreateAsyncScope();
		var holder = await scope.ServiceProvider.GetRequiredService<IAccountMaintenanceLock>().TryAcquireAsync(CancellationToken.None);
		holder.Should().NotBeNull();

		await runner.RunOnceAsync(CancellationToken.None);

		await using (var context = harness.OpenContext())
		{
			(await context.Set<AccountParkingSession>().SingleAsync()).HasPayload.Should().BeTrue("the pass was skipped");
		}

		await holder.DisposeAsync();
		await runner.RunOnceAsync(CancellationToken.None);
		await using var after = harness.OpenContext();
		(await after.Set<AccountParkingSession>().SingleAsync()).HasPayload.Should().BeFalse();
	}
	#endregion

	#region Vehicle Tests
	/// <summary>
	/// Verifies the vehicle: missing at first, created with If-None-Match, read with its ETag and a 304, replaced at the revision, refused
	/// when stale, and refused without a precondition.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_CreateReadAndReplace_ShouldFollowTheRevisions()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await VehicleMakesSeed.PublishAsync(harness, SecretMake);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		var missing = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);
		var withoutPrecondition = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle());

		var created = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly);
		var read = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);
		var notModified = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token, configure: request => request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"1\"")));
		var replaced = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle() with { Model = "Megane" }, IfMatch("\"1\""));
		var stale = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), IfMatch("\"1\""));
		var createOverExisting = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly);

		missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await ReadTypeAsync(missing)).Should().Be("AccountResource.NotFound");
		withoutPrecondition.StatusCode.Should().Be((HttpStatusCode)428);
		created.StatusCode.Should().Be(HttpStatusCode.OK);
		created.Headers.ETag!.Tag.Should().Be("\"1\"");
		read.Headers.ETag!.Tag.Should().Be("\"1\"");
		(await read.Content.ReadFromJsonAsync<ProfileVehicleSection>())!.Make.Should().Be(SecretMake);
		notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);
		replaced.Headers.ETag!.Tag.Should().Be("\"2\"");
		stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
		(await ReadTypeAsync(stale)).Should().Be("AccountResource.PreconditionFailed");
		createOverExisting.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
	}

	/// <summary>
	/// Verifies that a vehicle is stored in <c>account_vehicles</c>, that the payload at rest holds no plain text, and that the old
	/// profile route is gone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_Created_ShouldBeStoredEncryptedInItsOwnRow()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await VehicleMakesSeed.PublishAsync(harness, SecretMake);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly)).EnsureSuccessStatusCode();

		var oldRead = await SendAsync(harness, HttpMethod.Get, RemovedProfileRoute, token);
		var oldWrite = await SendAsync(harness, HttpMethod.Put, RemovedProfileRoute, token, Vehicle(), IfMatch("\"1\""));

		oldRead.StatusCode.Should().Be(HttpStatusCode.NotFound, "the route was removed with ADR-0043 follow-up B");
		oldWrite.StatusCode.Should().Be(HttpStatusCode.NotFound);
		await using var context = harness.OpenContext();
		var row = await context.Set<AccountVehicle>().SingleAsync();
		row.Revision.Should().Be(1);
		System.Text.Encoding.UTF8.GetString(row.Payload).Should().NotContain(SecretMake);
	}

	/// <summary>
	/// Verifies that a vehicle outside the limits is refused with the field in the problem, and that the route needs an access token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_WithInvalidInputOrWithoutAnAccessToken_ShouldRefuse()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;

		var invalid = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle() with { Make = string.Empty }, CreateOnly);
		var anonymous = await SendAsync(harness, HttpMethod.Get, VehicleRoute, null);

		invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await invalid.Content.ReadAsStringAsync()).Should().Contain("Make");
		anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	/// <summary>
	/// Verifies that a make that is not among the published vehicle makes is refused with a 400 and the code of the make error, in the
	/// language of the request, and that nothing is stored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_WithAMakeThatIsNotPublished_ShouldAnswer400WithTheMakeErrorAndStoreNothing()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await VehicleMakesSeed.PublishAsync(harness, SecretMake);
		var token = (await harness.SignInAsync(Subject)).AccessToken;

		var refused = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle() with { Make = "trabant" }, request => { CreateOnly(request); request.Headers.AcceptLanguage.ParseAdd("fr"); });
		var read = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);

		refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		using var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync());
		problem.RootElement.GetProperty("type").GetString().Should().Be("Vehicle.Make.Unknown");
		problem.RootElement.GetProperty("detail").GetString().Should().Be("Choisissez la marque dans la liste, ou Autre.");
		read.StatusCode.Should().Be(HttpStatusCode.NotFound);
	}

	/// <summary>
	/// Verifies that "other" is accepted whatever the server has published, and that a published make is accepted too.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_WithOtherOrAPublishedMake_ShouldBeStored()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await VehicleMakesSeed.PublishAsync(harness, SecretMake);
		var token = (await harness.SignInAsync(Subject)).AccessToken;

		var other = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle() with { Make = "other" }, CreateOnly);
		var published = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), IfMatch("\"1\""));

		other.StatusCode.Should().Be(HttpStatusCode.OK);
		published.StatusCode.Should().Be(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that a deleted vehicle stays deleted through the maintenance, and that a vehicle created again gets a revision above the
	/// deleted one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_Deleted_ShouldStayDeletedAndKeepTheRevisionsRising()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await VehicleMakesSeed.PublishAsync(harness, SecretMake);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly)).EnsureSuccessStatusCode();
		var runner = harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>();
		var deleted = await SendAsync(harness, HttpMethod.Delete, VehicleRoute, token, configure: IfMatch("\"1\""));
		await runner.RunOnceAsync(CancellationToken.None);

		var gone = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);
		var created = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly);

		deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
		gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await created.Content.ReadFromJsonAsync<ResourceRevisionResponse>())!.Revision.Should().Be(3);
	}

	/// <summary>
	/// Verifies that a payload of another resource moved into the vehicle row does not decrypt as a vehicle, because the purpose is part of
	/// what the cipher authenticates: the read is a server error that tells nothing of the cause.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_WithAPayloadOfAnotherResource_ShouldFailWithoutTheCause()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await VehicleMakesSeed.PublishAsync(harness, SecretMake);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly)).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, CardRoute, token, Card(), CreateOnly)).EnsureSuccessStatusCode();
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlRawAsync("UPDATE account_vehicles SET \"Payload\" = (SELECT \"Payload\" FROM account_cards LIMIT 1), \"KeyId\" = (SELECT \"KeyId\" FROM account_cards LIMIT 1)");
		}

		var read = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);

		read.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
		(await read.Content.ReadAsStringAsync()).Should().NotContain(SecretMake);
	}

	/// <summary>
	/// Verifies that the maintenance lock is taken once, refused to a second holder while it is held, and free again after the holder
	/// is disposed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task MaintenanceLock_ShouldBeTakenOnceAndReleasedOnDispose()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		await using var first = harness.Factory.Services.CreateAsyncScope();
		await using var second = harness.Factory.Services.CreateAsyncScope();

		var held = await first.ServiceProvider.GetRequiredService<IAccountMaintenanceLock>().TryAcquireAsync(CancellationToken.None);
		var refused = await second.ServiceProvider.GetRequiredService<IAccountMaintenanceLock>().TryAcquireAsync(CancellationToken.None);
		await held!.DisposeAsync();
		var again = await second.ServiceProvider.GetRequiredService<IAccountMaintenanceLock>().TryAcquireAsync(CancellationToken.None);

		held.Should().NotBeNull();
		refused.Should().BeNull();
		again.Should().NotBeNull();
		await again.DisposeAsync();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a valid card.
	/// </summary>
	/// <returns>The card.</returns>
	private static CardDocument Card()
	{
		return new CardDocument("Bruxelles", "A", new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), ["T1"], ["M1"], ["Lim1"], "CARD-1", "1-ABC-123");
	}

	/// <summary>
	/// Builds a valid parking session.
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
		return new ProfileVehicleSection(SecretMake, "Zoe", 2021, "Electric", "Unknown", ["Type2", "Ccs"], 52.0, 300, "1-ABC-123", Moment);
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
	/// Reads the type of a problem document.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <returns>The problem type.</returns>
	private static async Task<string?> ReadTypeAsync(HttpResponseMessage response)
	{
		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
		return document.RootElement.GetProperty("type").GetString();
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
