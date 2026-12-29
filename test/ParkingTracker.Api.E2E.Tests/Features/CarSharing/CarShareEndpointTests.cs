using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.ApiService.Features.AccountResources;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the shared car (ADR-0058) over the real API and database: the code and the join, both people
///              on one parking session, the revisions before, during and after the share, the refusals, the switch, the rate limit
///              and the daily removal of expired codes. A test keeps each account within the burst of 10 of the profile limit.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class CarShareEndpointTests
{
	#region Constants
	/// <summary>
	/// The route of the parked car.
	/// </summary>
	private const string SessionRoute = "/api/v1/me/parking-session";

	/// <summary>
	/// The route of the shared car.
	/// </summary>
	private const string ShareRoute = "/api/v1/me/car-share";

	/// <summary>
	/// The route that makes a code.
	/// </summary>
	private const string CodeRoute = ShareRoute + "/code";

	/// <summary>
	/// The route that joins.
	/// </summary>
	private const string JoinRoute = ShareRoute + "/join";

	/// <summary>
	/// The card number that only the owner may see.
	/// </summary>
	private const string CardNumber = "SECRET-4711";

	/// <summary>
	/// The plate that only the owner may see.
	/// </summary>
	private const string Plate = "9-ZZZ-999";
	#endregion

	#region Static Instances
	/// <summary>
	/// A published space.
	/// </summary>
	private static readonly GeoPoint Space = new(50.85, 4.35);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public CarShareEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Shared Session Tests
	/// <summary>
	/// Verifies that the member reads and moves the owner's car, never gets the decision or anything about the owner, and leaves
	/// with it for both.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Share_ShouldLetBothWorkOnOneCar()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		var card = new CardDocument("Bruxelles", "A", new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1), ["T1"], ["M1"], ["Lim1"], CardNumber, Plate);
		_ = (await SendAsync(harness, HttpMethod.Put, "/api/v1/me/card", owner, card, "*")).EnsureSuccessStatusCode();
		var ownerTag = await ParkAsync(harness, owner, Space, "*", new DecisionCodeDocument("Free", "HomeSector", []));
		var code = await CodeAsync(harness, owner);
		var joined = await SendAsync(harness, HttpMethod.Post, JoinRoute, member, new JoinCarShareRequest(code.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant()));
		var joinedText = await joined.Content.ReadAsStringAsync();

		var read = await SendAsync(harness, HttpMethod.Get, SessionRoute, member);
		var readText = await read.Content.ReadAsStringAsync();
		var moved = await SendAsync(harness, HttpMethod.Put, SessionRoute, member, Car(new GeoPoint(50.851, 4.35), new DecisionCodeDocument("Free", "HomeSector", [])), read.Headers.ETag!.Tag);
		var timed = await SendAsync(harness, HttpMethod.Put, SessionRoute + "/timer", member, new TimerDocument(DateTimeOffset.UtcNow.AddHours(1), 60), moved.Headers.ETag!.Tag);
		var seen = (await (await SendAsync(harness, HttpMethod.Get, SessionRoute, owner)).Content.ReadFromJsonAsync<ParkingSessionDocument>())!;
		var left = await SendAsync(harness, HttpMethod.Delete, SessionRoute, member, null, timed.Headers.ETag!.Tag);

		joined.StatusCode.Should().Be(HttpStatusCode.OK);
		read.StatusCode.Should().Be(HttpStatusCode.OK);
		read.Headers.ETag.Tag.Should().NotBe(ownerTag);
		(await read.Content.ReadFromJsonAsync<ParkingSessionDocument>())!.Decision.Should().BeNull();
		seen.Latitude.Should().BeApproximately(50.851, 1e-7);
		seen.Timer.Should().NotBeNull();
		seen.Decision.Should().BeNull("a member's decision comes from its own card");
		left.StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await SendAsync(harness, HttpMethod.Get, SessionRoute, owner)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(joinedText + readText).Should().NotContain(CardNumber).And.NotContain(Plate).And.NotContain(await AccountIdAsync(harness, owner));
		(await SendAsync(harness, HttpMethod.Get, "/api/v1/me/card", member)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		harness.Factory.Log.Lines.Should().NotContain(line => line.Contains(code, StringComparison.Ordinal) || line.Contains(code.Replace("-", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));
		(await ScalarAsync<string>(harness, "SELECT (code_hash IS NULL)::text AS \"Value\" FROM car_shares")).Should().Be("true");
	}

	/// <summary>
	/// Verifies that both sides get the same opaque key of a share, a later share another one, and no share none.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ShareKey_AcrossTwoShares_ShouldBeTheSameForBothAndNewForTheSecond()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		var before = await RoleAsync(harness, owner);
		var joined = await SendAsync(harness, HttpMethod.Post, JoinRoute, member, new JoinCarShareRequest(await CodeAsync(harness, owner)));
		var first = (await joined.Content.ReadFromJsonAsync<CarShareResponse>())!.ShareKey;
		var ownerKey = (await RoleAsync(harness, owner)).ShareKey;
		var memberKey = (await RoleAsync(harness, member)).ShareKey;
		_ = (await SendAsync(harness, HttpMethod.Delete, ShareRoute, member)).EnsureSuccessStatusCode();
		await JoinAsync(harness, owner, member);
		var second = (await RoleAsync(harness, member)).ShareKey;

		before.ShareKey.Should().BeNull();
		first.Should().NotBeNullOrEmpty();
		ownerKey.Should().Be(first);
		memberKey.Should().Be(first);
		second.Should().NotBeNullOrEmpty().And.NotBe(first);
	}

	/// <summary>
	/// Verifies that equal stored revisions of the two cars give neither a false 304 nor an accepted If-Match, after the join and
	/// after the share ended.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Revisions_AcrossJoinAndEnd_ShouldNeverMatchTheOtherCar()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		var ownTag = await ParkAsync(harness, member, Space, "*");
		_ = (await SendAsync(harness, HttpMethod.Delete, SessionRoute, member, null, ownTag)).EnsureSuccessStatusCode();
		var ownerTag = await ParkAsync(harness, owner, Space, "*");
		ownerTag.Should().Be(ownTag);
		await JoinAsync(harness, owner, member);

		var cached = await SendAsync(harness, HttpMethod.Get, SessionRoute, member, null, null, ownTag);
		var stale = await SendAsync(harness, HttpMethod.Put, SessionRoute, member, Car(Space, null), ownTag);
		var sharedTag = cached.Headers.ETag!.Tag;
		var current = await SendAsync(harness, HttpMethod.Get, SessionRoute, member, null, null, sharedTag);
		_ = (await SendAsync(harness, HttpMethod.Delete, ShareRoute, member)).EnsureSuccessStatusCode();
		var again = await ParkAsync(harness, member, Space, "*");
		var afterEnd = await SendAsync(harness, HttpMethod.Get, SessionRoute, member, null, null, sharedTag);
		var staleAfterEnd = await SendAsync(harness, HttpMethod.Put, SessionRoute, member, Car(Space, null), sharedTag);

		cached.StatusCode.Should().Be(HttpStatusCode.OK);
		stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
		current.StatusCode.Should().Be(HttpStatusCode.NotModified);
		again.Should().NotBe(sharedTag);
		afterEnd.StatusCode.Should().Be(HttpStatusCode.OK);
		staleAfterEnd.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
	}

	/// <summary>
	/// Verifies that while the car is shared neither person takes an occupied space, and that the join frees the one the owner
	/// held.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SharedCar_ShouldClaimNoOccupiedSpace()
	{
		await using var harness = await StartAsync();
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await seeder.PublishAsync("ixelles", SourceKind.Spaces, DateTimeOffset.UtcNow, (stager, id) => stager.StageReservedSpacesAsync(id, StreamSpaces()));
		}

		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		var consent = new PreferencesDocument(null, ShareOccupiedSpace: true, OccupiedSpaceNoticeVersion: OccupiedSpaceRules.NoticeVersion);
		_ = (await SendAsync(harness, HttpMethod.Put, "/api/v1/me/preferences", owner, consent)).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, "/api/v1/me/preferences", member, consent)).EnsureSuccessStatusCode();
		var tag = await ParkAsync(harness, owner, Space, "*");
		var before = await ClaimsAsync(harness);

		await JoinAsync(harness, owner, member);
		var joined = await ClaimsAsync(harness);
		var memberTag = (await SendAsync(harness, HttpMethod.Get, SessionRoute, member)).Headers.ETag!.Tag;
		_ = (await SendAsync(harness, HttpMethod.Put, SessionRoute, member, Car(Space, null), memberTag)).EnsureSuccessStatusCode();
		var afterMember = await ClaimsAsync(harness);
		var ownerTag = (await SendAsync(harness, HttpMethod.Get, SessionRoute, owner)).Headers.ETag!.Tag;
		_ = (await SendAsync(harness, HttpMethod.Put, SessionRoute, owner, Car(Space, null), ownerTag)).EnsureSuccessStatusCode();

		tag.Should().NotBeNull();
		before.Should().Be(1);
		joined.Should().Be(0);
		afterMember.Should().Be(0);
		(await ClaimsAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that erasing the owner's account ends the share and leaves the member its own, empty car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Erasure_OfTheOwner_ShouldEndTheShare()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		_ = await ParkAsync(harness, owner, Space, "*");
		await JoinAsync(harness, owner, member);

		_ = (await harness.DeleteAccountAsync(owner)).EnsureSuccessStatusCode();

		(await RoleAsync(harness, member)).Role.Should().Be(CarShareRoles.None);
		(await SendAsync(harness, HttpMethod.Get, SessionRoute, member)).StatusCode.Should().Be(HttpStatusCode.NotFound);
	}
	#endregion

	#region Refusal Tests
	/// <summary>
	/// Verifies every refusal of a join or a code, that a wrong code costs no car and that no chain of shares can form.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Join_Refusals_ShouldKeepTheCarAndFormNoChain()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		var third = (await harness.SignInAsync("third")).AccessToken;
		var ownTag = await ParkAsync(harness, member, Space, "*");
		var code = await CodeAsync(harness, owner);

		await RefusedAsync(harness, member, "AAAA-AAAA", HttpStatusCode.NotFound, "CarShare.CodeInvalid");
		await RefusedAsync(harness, owner, code, HttpStatusCode.Conflict, "CarShare.OwnCode");
		await RefusedAsync(harness, member, code, HttpStatusCode.Conflict, "CarShare.CarStillSaved");
		(await SendAsync(harness, HttpMethod.Get, SessionRoute, member)).StatusCode.Should().Be(HttpStatusCode.OK);
		_ = (await SendAsync(harness, HttpMethod.Delete, SessionRoute, member, null, ownTag)).EnsureSuccessStatusCode();
		(await SendAsync(harness, HttpMethod.Post, JoinRoute, member, new JoinCarShareRequest(code))).StatusCode.Should().Be(HttpStatusCode.OK);

		await RefusedAsync(harness, third, code, HttpStatusCode.NotFound, "CarShare.CodeInvalid");
		await ProblemAsync(await SendAsync(harness, HttpMethod.Post, CodeRoute, member), HttpStatusCode.Conflict, "CarShare.MemberCannotShare");
		await ProblemAsync(await SendAsync(harness, HttpMethod.Post, CodeRoute, owner), HttpStatusCode.Conflict, "CarShare.AlreadyShared");
		var other = await CodeAsync(harness, third);
		await RefusedAsync(harness, member, other, HttpStatusCode.Conflict, "CarShare.AlreadyMember");
		await RefusedAsync(harness, owner, other, HttpStatusCode.Conflict, "CarShare.OwnerCannotJoin");
		(await SendAsync(harness, HttpMethod.Post, JoinRoute, third, new JoinCarShareRequest(string.Empty))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await RoleAsync(harness, owner)).Role.Should().Be(CarShareRoles.Owner);
		(await RoleAsync(harness, member)).Role.Should().Be(CarShareRoles.Member);
		(await RoleAsync(harness, third)).CodeExpiresAt.Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that of two accounts entering each other's code at the same moment, and of two accounts entering one code, only one
	/// joins.
	/// </summary>
	/// <param name="crosswise">Whether the two enter each other's code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Join_AtTheSameMoment_ShouldLetOnlyOneThrough(bool crosswise)
	{
		await using var harness = await StartAsync();
		var first = (await harness.SignInAsync("first")).AccessToken;
		var second = (await harness.SignInAsync("second")).AccessToken;
		var third = (await harness.SignInAsync("third")).AccessToken;
		var firstCode = await CodeAsync(harness, first);
		var secondCode = crosswise ? await CodeAsync(harness, second) : null;

		var answers = await Task.WhenAll(
			SendAsync(harness, HttpMethod.Post, JoinRoute, crosswise ? first : second, new JoinCarShareRequest(secondCode ?? firstCode)),
			SendAsync(harness, HttpMethod.Post, JoinRoute, crosswise ? second : third, new JoinCarShareRequest(firstCode)));

		answers.Count(answer => answer.StatusCode == HttpStatusCode.OK).Should().Be(1);
		(await ScalarAsync<int>(harness, "SELECT count(*)::int AS \"Value\" FROM car_shares WHERE member_account_id IS NOT NULL")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that codes and joins are limited to 10 per hour and account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CodesAndJoins_OverTheLimit_ShouldAnswer429()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		for (var i = 0; i < 9; i++)
		{
			_ = (await SendAsync(harness, HttpMethod.Post, CodeRoute, owner)).EnsureSuccessStatusCode();
		}

		(await SendAsync(harness, HttpMethod.Post, JoinRoute, owner, new JoinCarShareRequest("AAAA-AAAA"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await SendAsync(harness, HttpMethod.Post, CodeRoute, owner)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
		(await SendAsync(harness, HttpMethod.Post, JoinRoute, owner, new JoinCarShareRequest("AAAA-AAAA"))).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
		(await SendAsync(harness, HttpMethod.Get, ShareRoute, owner)).StatusCode.Should().Be(HttpStatusCode.OK);
	}
	#endregion

	#region Switch Tests
	/// <summary>
	/// Verifies that switched off no code or join is taken, a share that exists is ignored by the session, only the owner sees
	/// it, either can stop it, and the client configuration says nothing of sharing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SwitchedOff_ShouldRefuseSharingAndKeepTheOwnCar()
	{
		await using var harness = await StartAsync(enabled: false);
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		var ownTag = await ParkAsync(harness, member, Space, "*");
		_ = await ParkAsync(harness, owner, new GeoPoint(50.86, 4.35), "*");

		await ProblemAsync(await SendAsync(harness, HttpMethod.Post, CodeRoute, owner), HttpStatusCode.NotFound, "CarShare.SwitchedOff");
		await ProblemAsync(await SendAsync(harness, HttpMethod.Post, JoinRoute, member, new JoinCarShareRequest("AAAA-AAAA")), HttpStatusCode.NotFound, "CarShare.SwitchedOff");
		await SeedShareAsync(harness, await AccountIdAsync(harness, owner), await AccountIdAsync(harness, member));
		var read = await SendAsync(harness, HttpMethod.Get, SessionRoute, member);
		var memberRole = await RoleAsync(harness, member);
		var ownerRole = await RoleAsync(harness, owner);
		var configuration = await (await SendAsync(harness, HttpMethod.Get, "/api/v1/client-config", member)).Content.ReadAsStringAsync();
		var stopped = await SendAsync(harness, HttpMethod.Delete, ShareRoute, member);

		read.Headers.ETag!.Tag.Should().Be(ownTag);
		memberRole.Should().Be(new CarShareResponse(CarShareRoles.None, null, null));
		ownerRole.Role.Should().Be(CarShareRoles.Owner);
		configuration.Should().NotContain("carSharing");
		stopped.StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await RoleAsync(harness, owner)).Role.Should().Be(CarShareRoles.None);
		(await SendAsync(harness, HttpMethod.Delete, ShareRoute, member)).StatusCode.Should().Be(HttpStatusCode.NoContent);
	}

	/// <summary>
	/// Verifies that the client configuration says that sharing is on, and that the routes need a sign-in.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SwitchedOn_ShouldBeToldToThePhoneAndNeedASignIn()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;

		var configuration = await (await SendAsync(harness, HttpMethod.Get, "/api/v1/client-config", owner)).Content.ReadAsStringAsync();

		configuration.Should().Contain("\"carSharing\":true");
		(await SendAsync(harness, HttpMethod.Get, ShareRoute, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await SendAsync(harness, HttpMethod.Post, CodeRoute, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}
	#endregion

	#region Clean Up Tests
	/// <summary>
	/// Verifies that the daily maintenance removes an expired code and keeps a share with a member.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DailyMaintenance_ShouldRemoveExpiredCodesOnly()
	{
		await using var harness = await StartAsync();
		var owner = (await harness.SignInAsync("owner")).AccessToken;
		var member = (await harness.SignInAsync("member")).AccessToken;
		var other = (await harness.SignInAsync("other")).AccessToken;
		await JoinAsync(harness, owner, member);
		var code = await CodeAsync(harness, other);
		using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlAsync($"UPDATE car_shares SET code_expires_at = now() - interval '1 second' WHERE code_hash IS NOT NULL");
		}

		await RefusedAsync(harness, (await harness.SignInAsync("late")).AccessToken, code, HttpStatusCode.NotFound, "CarShare.CodeInvalid");
		await harness.Factory.Services.GetRequiredService<AccountMaintenanceRunner>().RunOnceAsync(CancellationToken.None);

		(await ScalarAsync<int>(harness, "SELECT count(*)::int AS \"Value\" FROM car_shares")).Should().Be(1);
		(await RoleAsync(harness, member)).Role.Should().Be(CarShareRoles.Member);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the API with the switches of the shared car and the occupied spaces.
	/// </summary>
	/// <param name="enabled">Whether a car can be shared.</param>
	/// <returns>The harness.</returns>
	private Task<SignInHarness> StartAsync(bool enabled = true)
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["CarSharing:Enabled"] = enabled ? "true" : "false",
			["OccupiedSpaces:Enabled"] = "true",
		};
		return SignInHarness.StartAsync(server, settings: settings);
	}

	/// <summary>
	/// Streams the one published space.
	/// </summary>
	/// <returns>The spaces.</returns>
	private static async IAsyncEnumerable<ReservedSpace> StreamSpaces()
	{
		await Task.Yield();
		yield return new ReservedSpace(Space, 4);
	}

	/// <summary>
	/// Builds a parked car.
	/// </summary>
	/// <param name="position">Where it stands.</param>
	/// <param name="decision">The decision, or <see langword="null"/>.</param>
	/// <returns>The document.</returns>
	private static ParkingSessionDocument Car(GeoPoint position, DecisionCodeDocument? decision) => new(DateTimeOffset.UtcNow.AddMinutes(-1), position.Latitude, position.Longitude, null, null, decision, null, true);

	/// <summary>
	/// Parks the car of an account.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The account.</param>
	/// <param name="position">Where.</param>
	/// <param name="tag">The revision to replace, or <c>*</c>.</param>
	/// <param name="decision">The decision, or <see langword="null"/>.</param>
	/// <returns>The new entity tag.</returns>
	private static async Task<string> ParkAsync(SignInHarness harness, string accessToken, GeoPoint position, string tag, DecisionCodeDocument? decision = null)
	{
		var saved = (await SendAsync(harness, HttpMethod.Put, SessionRoute, accessToken, Car(position, decision), tag).ConfigureAwait(false)).EnsureSuccessStatusCode();
		return saved.Headers.ETag!.Tag;
	}

	/// <summary>
	/// Makes a code.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The account.</param>
	/// <returns>The code.</returns>
	private static async Task<string> CodeAsync(SignInHarness harness, string accessToken)
	{
		var answer = (await SendAsync(harness, HttpMethod.Post, CodeRoute, accessToken).ConfigureAwait(false)).EnsureSuccessStatusCode();
		var code = (await answer.Content.ReadFromJsonAsync<CarShareCodeResponse>().ConfigureAwait(false))!.Code;
		code.Should().MatchRegex("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$");
		return code;
	}

	/// <summary>
	/// Lets the member join the owner's car.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="owner">The owner.</param>
	/// <param name="member">The member.</param>
	/// <returns>A task that completes when the member joined.</returns>
	private static async Task JoinAsync(SignInHarness harness, string owner, string member)
	{
		var code = await CodeAsync(harness, owner).ConfigureAwait(false);
		_ = (await SendAsync(harness, HttpMethod.Post, JoinRoute, member, new JoinCarShareRequest(code)).ConfigureAwait(false)).EnsureSuccessStatusCode();
	}

	/// <summary>
	/// Reads the role of an account.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The account.</param>
	/// <returns>The answer.</returns>
	private static async Task<CarShareResponse> RoleAsync(SignInHarness harness, string accessToken)
	{
		var answer = (await SendAsync(harness, HttpMethod.Get, ShareRoute, accessToken).ConfigureAwait(false)).EnsureSuccessStatusCode();
		return (await answer.Content.ReadFromJsonAsync<CarShareResponse>().ConfigureAwait(false))!;
	}

	/// <summary>
	/// Checks that a join is refused.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The account.</param>
	/// <param name="code">The code.</param>
	/// <param name="status">The status.</param>
	/// <param name="error">The error code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	private static async Task RefusedAsync(SignInHarness harness, string accessToken, string code, HttpStatusCode status, string error)
	{
		var answer = await SendAsync(harness, HttpMethod.Post, JoinRoute, accessToken, new JoinCarShareRequest(code)).ConfigureAwait(false);
		await ProblemAsync(answer, status, error).ConfigureAwait(false);
	}

	/// <summary>
	/// Checks a problem answer.
	/// </summary>
	/// <param name="answer">The answer.</param>
	/// <param name="status">The status.</param>
	/// <param name="error">The error code.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	private static async Task ProblemAsync(HttpResponseMessage answer, HttpStatusCode status, string error)
	{
		answer.StatusCode.Should().Be(status);
		(await answer.Content.ReadAsStringAsync().ConfigureAwait(false)).Should().Contain(error);
	}

	/// <summary>
	/// Reads the identifier of an account as the database writes it.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The account.</param>
	/// <returns>The identifier.</returns>
	private static async Task<string> AccountIdAsync(SignInHarness harness, string accessToken)
	{
		var me = (await harness.GetMeAsync(accessToken).ConfigureAwait(false)).EnsureSuccessStatusCode();
		using var document = System.Text.Json.JsonDocument.Parse(await me.Content.ReadAsStringAsync().ConfigureAwait(false));
		return document.RootElement.GetProperty("accountId").GetString()!;
	}

	/// <summary>
	/// Writes a joined share, as one left from before the switch was turned off.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="owner">The owner's identifier.</param>
	/// <param name="member">The member's identifier.</param>
	/// <returns>A task that completes when it is written.</returns>
	private static async Task SeedShareAsync(SignInHarness harness, string owner, string member)
	{
		using var context = harness.OpenContext();
		_ = await context.Database.ExecuteSqlAsync($"INSERT INTO car_shares (owner_account_id, member_account_id, revision_base, joined_on) VALUES ({Guid.Parse(owner)}, {Guid.Parse(member)}, 2147483648, '2026-12-28')").ConfigureAwait(false);
	}

	/// <summary>
	/// Counts the occupied spaces.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The count.</returns>
	private static Task<int> ClaimsAsync(SignInHarness harness) => ScalarAsync<int>(harness, "SELECT count(*)::int AS \"Value\" FROM occupied_spaces");

	/// <summary>
	/// Reads one value from the database.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="harness">The harness.</param>
	/// <param name="query">The query, with the column <c>Value</c>.</param>
	/// <returns>The value.</returns>
	private static async Task<T> ScalarAsync<T>(SignInHarness harness, string query)
	{
		using var context = harness.OpenContext();
		return (await context.Database.SqlQueryRaw<T>(query).ToListAsync().ConfigureAwait(false)).Single();
	}

	/// <summary>
	/// Sends one request.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The method.</param>
	/// <param name="route">The route.</param>
	/// <param name="accessToken">The account, or <see langword="null"/>.</param>
	/// <param name="body">The body, or <see langword="null"/>.</param>
	/// <param name="tag">The revision for <c>If-Match</c>, <c>*</c> for <c>If-None-Match</c>, or <see langword="null"/>.</param>
	/// <param name="cached">The entity tag of a kept copy, sent as <c>If-None-Match</c>.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string route, string? accessToken, object? body = null, string? tag = null, string? cached = null)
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

		if (tag is not null)
		{
			_ = request.Headers.TryAddWithoutValidation(string.Equals(tag, "*", StringComparison.Ordinal) ? "If-None-Match" : "If-Match", tag);
		}

		if (cached is not null)
		{
			_ = request.Headers.TryAddWithoutValidation("If-None-Match", cached);
		}

		return harness.Client.SendAsync(request);
	}
	#endregion
}
