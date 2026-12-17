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
///              delete (card, vehicle and parking session), the split that is retried after a key failure and marks a damaged payload as
///              moved and empties it, the maintenance that skips a profile that failed today and runs on one instance at a time, the
///              favourites that an empty list replaces, and the vehicle route that serves <c>account_vehicles</c>, copies the vehicle of
///              the old profile once and lets a vehicle written since win over it.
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
	private const string Subject = "google-subject-hardening";

	/// <summary>
	/// The Google subject of a second user.
	/// </summary>
	private const string OtherSubject = "google-subject-hardening-other";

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

	#region Split Tests
	/// <summary>
	/// Verifies that a profile whose key is not configured is not marked as split, so the next pass tries again, and that the failure is
	/// recorded for the day so the lists of the day leave it out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Split_WithAnUnknownKey_ShouldLeaveTheProfileUnsplitAndSkipItForTheDay()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile());
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlRawAsync("UPDATE account_profiles SET \"KeyId\" = '0badc0de'");
		}

		var read = await SendAsync(harness, HttpMethod.Get, CardRoute, token);
		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);

		read.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
		await using var after = harness.OpenContext();
		var profile = await after.Set<AccountProfile>().SingleAsync();
		profile.IsMoved.Should().BeFalse("a key that is back with the next deploy must still find the document");
		profile.MaintenanceFailedOn.Should().Be(DateOnly.FromDateTime(DateTime.UtcNow));
		await using var scope = harness.Factory.Services.CreateAsyncScope();
		var store = scope.ServiceProvider.GetRequiredService<IAccountMaintenanceStore>();
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		(await store.ListProfilesToSplitAsync(today, 10, CancellationToken.None)).Should().BeEmpty();
		(await store.ListProfilesToSplitAsync(today.AddDays(1), 10, CancellationToken.None)).Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a payload that is damaged for good (the authentication tag does not match) is marked as split without rows, so it
	/// stops being retried.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Split_WithADamagedPayload_ShouldMarkTheProfileAsMovedWithoutRows()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile());
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlRawAsync("UPDATE account_profiles SET \"Payload\" = set_byte(\"Payload\", 20, get_byte(\"Payload\", 20) # 255)");
		}

		var read = await SendAsync(harness, HttpMethod.Get, CardRoute, token);

		read.StatusCode.Should().Be(HttpStatusCode.NotFound);
		await using var after = harness.OpenContext();
		var damaged = await after.Set<AccountProfile>().SingleAsync();
		damaged.IsMoved.Should().BeTrue();
		damaged.HasPayload.Should().BeFalse("nobody can read the payload, so it must not hold up the drop of the table");
		(await after.Set<AccountCard>().CountAsync()).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a favourites list the old app emptied replaces the favourites of the places when it is the newer one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Split_WithAnEmptyNewerFavouritesList_ShouldReplaceTheFavourites()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Post, PlacesRoute + "/favourites", token, Place("Gym"), IfMatch("\"0\""))).EnsureSuccessStatusCode();
		var newer = Profile() with { Favourites = new ProfileFavouritesSection(DateTimeOffset.UtcNow.AddHours(1), []) };
		await LegacyProfileSeeder.SeedAsync(harness, token, newer);

		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);

		var places = (await (await SendAsync(harness, HttpMethod.Get, PlacesRoute, token)).Content.ReadFromJsonAsync<PlacesDocument>())!;
		places.Favourites.Should().BeEmpty();
		places.Home!.Label.Should().Be("Home");
	}
	#endregion

	#region Maintenance Tests
	/// <summary>
	/// Verifies that a profile that failed before today is listed after the ones that never failed, so a profile that cannot be split does
	/// not starve the others.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Lists_WithAProfileThatFailedYesterday_ShouldPutItAfterTheOthers()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var first = (await harness.SignInAsync(Subject)).AccessToken;
		var second = (await harness.SignInAsync(OtherSubject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, first, Profile());
		await LegacyProfileSeeder.SeedAsync(harness, second, Profile());
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		await using var context = harness.OpenContext();
		var failed = (await context.Set<AccountProfile>().OrderBy(profile => profile.UpdatedOn).ThenBy(profile => profile.Id).FirstAsync()).Id;
		_ = await context.Database.ExecuteSqlAsync($"UPDATE account_profiles SET \"MaintenanceFailedOn\" = {today.AddDays(-1)} WHERE \"Id\" = {failed.Value}");
		await using var scope = harness.Factory.Services.CreateAsyncScope();

		var listed = await scope.ServiceProvider.GetRequiredService<IAccountMaintenanceStore>().ListProfilesToSplitAsync(today, 10, CancellationToken.None);

		listed.Should().HaveCount(2);
		listed[^1].Should().Be(failed);
	}

	/// <summary>
	/// Verifies that a pass does nothing while another instance holds the maintenance lock, and runs once the lock is free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Maintenance_WhileAnotherInstanceHoldsTheLock_ShouldSkipThePass()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile());
		var runner = harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>();
		await using var scope = harness.Factory.Services.CreateAsyncScope();
		var holder = await scope.ServiceProvider.GetRequiredService<IAccountMaintenanceLock>().TryAcquireAsync(CancellationToken.None);
		holder.Should().NotBeNull();

		await runner.RunOnceAsync(CancellationToken.None);

		await using (var context = harness.OpenContext())
		{
			(await context.Set<AccountProfile>().SingleAsync()).IsMoved.Should().BeFalse("the pass was skipped");
		}

		await holder.DisposeAsync();
		await runner.RunOnceAsync(CancellationToken.None);
		await using var after = harness.OpenContext();
		(await after.Set<AccountProfile>().SingleAsync()).IsMoved.Should().BeTrue();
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
	/// Verifies that an account without a profile gets its vehicle in <c>account_vehicles</c> and no profile row at all, that the payload
	/// at rest holds no plain text, and that the old route is gone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_ForAnAccountWithoutAProfile_ShouldStoreItEncryptedInItsOwnRow()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly)).EnsureSuccessStatusCode();

		var oldRead = await SendAsync(harness, HttpMethod.Get, RemovedProfileRoute, token);
		var oldWrite = await SendAsync(harness, HttpMethod.Put, RemovedProfileRoute, token, Profile(), IfMatch("\"1\""));

		oldRead.StatusCode.Should().Be(HttpStatusCode.NotFound, "the route was removed with ADR-0043 follow-up B");
		oldWrite.StatusCode.Should().Be(HttpStatusCode.NotFound);
		await using var context = harness.OpenContext();
		(await context.Set<AccountProfile>().CountAsync()).Should().Be(0, "the vehicle no longer needs a profile row");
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
	/// Verifies that a vehicle copied from the old profile can be deleted and stays deleted through the maintenance (the old payload does not
	/// bring it back), and that a vehicle created again gets a revision above the deleted one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_CopiedFromTheProfileThenDeleted_ShouldStayDeletedAndKeepTheRevisionsRising()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));
		var runner = harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>();
		await runner.RunOnceAsync(CancellationToken.None);
		var deleted = await SendAsync(harness, HttpMethod.Delete, VehicleRoute, token, configure: IfMatch("\"2\""));
		await runner.RunOnceAsync(CancellationToken.None);

		var gone = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);
		var created = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly);

		deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
		gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await created.Content.ReadFromJsonAsync<ResourceRevisionResponse>())!.Revision.Should().Be(4);
	}

	/// <summary>
	/// Verifies that the copied vehicle starts above the revision of the profile, so an <c>ETag</c> that the phone holds from the profile
	/// (revision 1) is refused with 412 and the current one is accepted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_CopiedFromTheProfile_ShouldRefuseTheOldProfileETag()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));

		var stale = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), IfMatch("\"1\""));
		var current = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), IfMatch("\"2\""));

		stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
		current.StatusCode.Should().Be(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that a vehicle that was written through its own route wins over the vehicle in the old profile: the first read copies
	/// nothing over it and still empties the payload.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_WrittenBeforeTheCopy_ShouldWinOverTheOldPayload()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		_ = (await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly)).EnsureSuccessStatusCode();
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle() with { Make = "oldmake" }));

		var read = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);

		read.StatusCode.Should().Be(HttpStatusCode.OK);
		(await read.Content.ReadFromJsonAsync<ProfileVehicleSection>())!.Make.Should().Be(SecretMake);
		read.Headers.ETag!.Tag.Should().Be("\"1\"");
		await using var context = harness.OpenContext();
		(await context.Set<AccountProfile>().SingleAsync()).HasPayload.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an old profile payload that is damaged for good yields no vehicle: the read is a not-found, the vehicle can be
	/// created, and the payload is emptied so it cannot hold up the drop of the table.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Vehicle_WithADamagedProfilePayload_ShouldBeReadAsNoVehicleAndBeCreatable()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlRawAsync("UPDATE account_profiles SET \"Payload\" = set_byte(\"Payload\", 20, get_byte(\"Payload\", 20) # 255)");
		}

		var read = await SendAsync(harness, HttpMethod.Get, VehicleRoute, token);
		var created = await SendAsync(harness, HttpMethod.Put, VehicleRoute, token, Vehicle(), CreateOnly);

		read.StatusCode.Should().Be(HttpStatusCode.NotFound);
		created.StatusCode.Should().Be(HttpStatusCode.OK);
		await using var after = harness.OpenContext();
		var profile = await after.Set<AccountProfile>().SingleAsync();
		profile.HasPayload.Should().BeFalse();
		profile.IsMoved.Should().BeTrue();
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
	/// Verifies that a profile payload whose key id cannot even be read is damaged for good: the pass moves the profile without rows and
	/// empties the payload, and does not count it as a failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Maintenance_WithAKeyIdThatCannotBeRead_ShouldEmptyThePayloadWithoutRows()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlRawAsync("UPDATE account_profiles SET \"KeyId\" = 'zz'");
		}

		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);

		await using var after = harness.OpenContext();
		var profile = await after.Set<AccountProfile>().SingleAsync();
		profile.IsMoved.Should().BeTrue();
		profile.HasPayload.Should().BeFalse();
		profile.MaintenanceFailedOn.Should().BeNull();
		(await after.Set<AccountVehicle>().CountAsync()).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a payload under a well-formed key id the server does not hold (a key that is missing or was rotated away) is never
	/// emptied: nothing is copied, the payload stays for the day the key is back, and the profile is marked as failed for today.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Maintenance_WithAnUnknownKey_ShouldKeepThePayloadAndFailTheProfileForToday()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));
		await using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlRawAsync("UPDATE account_profiles SET \"KeyId\" = '0a1b2c3d'");
		}

		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);

		await using var after = harness.OpenContext();
		var profile = await after.Set<AccountProfile>().SingleAsync();
		profile.HasPayload.Should().BeTrue();
		profile.MaintenanceFailedOn.Should().NotBeNull();
		(await after.Set<AccountVehicle>().CountAsync()).Should().Be(0);
	}

	/// <summary>
	/// Verifies the list of the profiles to move: a profile whose payload was emptied by the pass is not listed, one that holds a payload
	/// again is, and one that failed today is left out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListProfilesToSplit_ShouldListProfilesThatStillHoldAPayloadAndDidNotFailToday()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var token = (await harness.SignInAsync(Subject)).AccessToken;
		await LegacyProfileSeeder.SeedAsync(harness, token, Profile(Vehicle()));
		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		await using var context = harness.OpenContext();
		await using var scope = harness.Factory.Services.CreateAsyncScope();
		var store = scope.ServiceProvider.GetRequiredService<IAccountMaintenanceStore>();

		var done = await store.ListProfilesToSplitAsync(today, 10, CancellationToken.None);
		_ = await context.Database.ExecuteSqlAsync($"UPDATE account_profiles SET \"Payload\" = '\\x010203'::bytea");
		var due = await store.ListProfilesToSplitAsync(today, 10, CancellationToken.None);
		await store.RecordMaintenanceFailureAsync((await context.Set<AccountProfile>().SingleAsync()).Id, today, CancellationToken.None);
		var afterFailure = await store.ListProfilesToSplitAsync(today, 10, CancellationToken.None);

		done.Should().BeEmpty();
		due.Should().ContainSingle();
		afterFailure.Should().BeEmpty();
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
	/// Builds a valid place inside the region.
	/// </summary>
	/// <param name="label">The label.</param>
	/// <returns>The place.</returns>
	private static PlaceDocument Place(string label)
	{
		return new PlaceDocument(label, 50.8467, 4.3525, "Rue de la Loi 16");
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
			new ProfileCardSection("Bruxelles", "A1", new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), ["T1"], ["M1"], ["Lim1"], "CARD-1", "1-ABC-123", Moment));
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
