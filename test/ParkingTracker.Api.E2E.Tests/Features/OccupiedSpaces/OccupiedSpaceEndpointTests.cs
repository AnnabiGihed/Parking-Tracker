using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.ClientConfig;
using ParkingTracker.Contracts.Features.OccupiedSpaces;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the occupied spaces (ADR-0054) over the real API and database: another signed-in user sees the space of
///              a driver who consents and confirmed it, and it is gone after the car leaves, the consent is withdrawn, the driver signs out or
///              the account is erased. Without the switch, the consent, the confirmation or a published space there is nothing to see.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class OccupiedSpaceEndpointTests
{
	#region Constants
	/// <summary>
	/// The route of the occupied spaces with a box around the sample spaces.
	/// </summary>
	private const string SpacesRoute = "/api/v1/occupied-spaces?bbox=4.34,50.84,4.36,50.86";

	/// <summary>
	/// The route of the parked car.
	/// </summary>
	private const string SessionRoute = "/api/v1/me/parking-session";

	/// <summary>
	/// The route of the preferences.
	/// </summary>
	private const string PreferencesRoute = "/api/v1/me/preferences";
	#endregion

	#region Static Instances
	/// <summary>
	/// A published space.
	/// </summary>
	private static readonly GeoPoint First = new(50.85, 4.35);

	/// <summary>
	/// Another published space, about ten metres further.
	/// </summary>
	private static readonly GeoPoint Second = new(50.8501, 4.35);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public OccupiedSpaceEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Life Of A Space Tests
	/// <summary>
	/// Verifies the whole life of a space: taken, seen by another user, moved with the car, and free after the car leaves.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Space_FromParkingToLeaving_ShouldFollowTheCar()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		var other = (await harness.SignInAsync("other")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);

		var tag = await ParkAsync(harness, driver, First, null);
		AssertAt(await ReadAsync(harness, other), First);

		tag = await ParkAsync(harness, driver, Second, tag);
		AssertAt(await ReadAsync(harness, other), Second);

		_ = (await SendAsync(harness, HttpMethod.Delete, SessionRoute, driver, null, tag)).EnsureSuccessStatusCode();
		(await ReadAsync(harness, other)).Should().BeEmpty();
		(await CountAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a change of the timer keeps the space of the car, so that it is still freed when the car leaves.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task TimerChange_ShouldKeepTheSpaceUntilTheCarLeaves()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		var tag = await ParkAsync(harness, driver, First, null);

		var timed = await SendAsync(harness, HttpMethod.Put, SessionRoute + "/timer", driver, new TimerDocument(DateTimeOffset.UtcNow.AddHours(1), 60), tag);
		AssertAt(await ReadAsync(harness, driver), First);

		_ = (await SendAsync(harness, HttpMethod.Delete, SessionRoute, driver, null, timed.EnsureSuccessStatusCode().Headers.ETag!.Tag)).EnsureSuccessStatusCode();
		(await CountAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that two drivers in the same space are shown once, and that it stays taken until both have left.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Space_ClaimedByTwoDrivers_ShouldBeShownOnce()
	{
		await using var harness = await StartAsync();
		var one = (await harness.SignInAsync("one")).AccessToken;
		var two = (await harness.SignInAsync("two")).AccessToken;
		await ConsentAsync(harness, one, shares: true);
		await ConsentAsync(harness, two, shares: true);
		var tag = await ParkAsync(harness, one, First, null);
		_ = await ParkAsync(harness, two, First, null);

		AssertAt(await ReadAsync(harness, one), First);
		_ = (await SendAsync(harness, HttpMethod.Delete, SessionRoute, one, null, tag)).EnsureSuccessStatusCode();

		AssertAt(await ReadAsync(harness, one), First);
	}

	/// <summary>
	/// Verifies that withdrawing the consent frees the space at once while the car stays saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Withdrawal_ShouldFreeTheSpaceAndKeepTheCar()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		_ = await ParkAsync(harness, driver, First, null);

		await ConsentAsync(harness, driver, shares: false);

		(await CountAsync(harness)).Should().Be(0);
		(await SendAsync(harness, HttpMethod.Get, SessionRoute, driver)).StatusCode.Should().Be(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that signing out frees the space.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignOut_ShouldFreeTheSpace()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		_ = await ParkAsync(harness, driver, First, null);

		_ = (await harness.SignOutAsync(driver)).EnsureSuccessStatusCode();

		(await CountAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that erasing the account frees the space.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Erasure_ShouldFreeTheSpace()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		_ = await ParkAsync(harness, driver, First, null);

		_ = (await harness.DeleteAccountAsync(driver)).EnsureSuccessStatusCode();

		(await CountAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a space whose end has passed is not shown, also before the clean-up deletes it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Space_PastItsEnd_ShouldNotBeShown()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		_ = await ParkAsync(harness, driver, First, null);

		using (var context = harness.OpenContext())
		{
			_ = await context.Database.ExecuteSqlAsync($"UPDATE occupied_spaces SET expires_at = now() - interval '1 second'");
		}

		(await ReadAsync(harness, driver)).Should().BeEmpty();
		(await CountAsync(harness)).Should().Be(1);
	}
	#endregion

	#region Nothing To See Tests
	/// <summary>
	/// Verifies that the car is saved but no space is taken without the consent, without a confirmation, or away from a published space.
	/// </summary>
	/// <param name="consents">Whether the driver consents.</param>
	/// <param name="confirmed">Whether the driver confirmed the space.</param>
	/// <param name="latitude">The latitude of the car.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false, true, 50.85)]
	[InlineData(true, false, 50.85)]
	[InlineData(true, true, 50.851)]
	public async Task Park_WithoutAllConditions_ShouldTakeNoSpace(bool consents, bool confirmed, double latitude)
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		if (consents)
		{
			await ConsentAsync(harness, driver, shares: true);
		}

		_ = await ParkAsync(harness, driver, new GeoPoint(latitude, 4.35), null, confirmed);

		(await CountAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that nothing is taken or shown while the feature is off, and that the client configuration says so to the phone.
	/// </summary>
	/// <param name="enabled">Whether the feature is on.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Switch_ShouldDecideWhatIsShownAndWhatThePhoneOffers(bool enabled)
	{
		await using var harness = await StartAsync(enabled);
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		_ = await ParkAsync(harness, driver, First, null);

		(await ReadAsync(harness, driver)).Should().HaveCount(enabled ? 1 : 0);
		(await CountAsync(harness)).Should().Be(enabled ? 1 : 0);
		var configuration = await SendAsync(harness, HttpMethod.Get, "/api/v1/client-config", driver);
		(await configuration.Content.ReadFromJsonAsync<ClientConfigResponse>())!.OccupiedSpaces.Should().Be(enabled);
	}

	/// <summary>
	/// Verifies that only a signed-in user can read, that a bad box is refused, and that the answer names nothing but positions.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_ShouldNeedASignInAndGiveOnlyPositions()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		_ = await ParkAsync(harness, driver, First, null);

		(await SendAsync(harness, HttpMethod.Get, SpacesRoute, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await SendAsync(harness, HttpMethod.Get, "/api/v1/occupied-spaces?bbox=here", driver)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		var answer = await SendAsync(harness, HttpMethod.Get, SpacesRoute, driver);

		answer.Headers.CacheControl!.Private.Should().BeTrue();
		using var document = System.Text.Json.JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
		var space = document.RootElement.EnumerateObject().Should().ContainSingle().Which.Value.EnumerateArray().Should().ContainSingle().Which;
		space.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("latitude", "longitude");
	}

	/// <summary>
	/// Verifies that the driver never gets the identifier of the claim back, so a phone cannot send or leak one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkingSession_ShouldNotShowTheClaim()
	{
		await using var harness = await StartAsync();
		var driver = (await harness.SignInAsync("driver")).AccessToken;
		await ConsentAsync(harness, driver, shares: true);
		_ = await ParkAsync(harness, driver, First, null);

		var body = await (await SendAsync(harness, HttpMethod.Get, SessionRoute, driver)).Content.ReadAsStringAsync();

		body.Should().Contain("spaceConfirmed").And.NotContainEquivalentOf("claim");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the API with two published spaces.
	/// </summary>
	/// <param name="enabled">Whether the feature is on.</param>
	/// <returns>The harness.</returns>
	private async Task<SignInHarness> StartAsync(bool enabled = true)
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal) { ["OccupiedSpaces:Enabled"] = enabled ? "true" : "false" };
		var harness = await SignInHarness.StartAsync(server, settings: settings).ConfigureAwait(false);
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await seeder.PublishAsync("ixelles", SourceKind.Spaces, DateTimeOffset.UtcNow, (stager, id) => stager.StageReservedSpacesAsync(id, StreamSpaces())).ConfigureAwait(false);
		}

		return harness;
	}

	/// <summary>
	/// Streams the published spaces, as an upstream would.
	/// </summary>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<ReservedSpace> StreamSpaces()
	{
		await Task.Yield();
		yield return new ReservedSpace(First, 4);
		yield return new ReservedSpace(Second, 4);
	}

	/// <summary>
	/// Gives or withdraws the consent to show the exact space.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <param name="shares">Whether the driver shares.</param>
	/// <returns>A task that completes when the choice is stored.</returns>
	private static async Task ConsentAsync(SignInHarness harness, string accessToken, bool shares)
	{
		var document = new PreferencesDocument(null, ShareOccupiedSpace: shares, OccupiedSpaceNoticeVersion: shares ? OccupiedSpaceRules.NoticeVersion : null);
		_ = (await SendAsync(harness, HttpMethod.Put, PreferencesRoute, accessToken, document).ConfigureAwait(false)).EnsureSuccessStatusCode();
	}

	/// <summary>
	/// Saves the parked car.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <param name="position">Where the car stands.</param>
	/// <param name="tag">The tag of the stored car, or <see langword="null"/> to create it.</param>
	/// <param name="confirmed">Whether the driver confirmed the space.</param>
	/// <returns>The tag of the saved car.</returns>
	private static async Task<string> ParkAsync(SignInHarness harness, string accessToken, GeoPoint position, string? tag, bool confirmed = true)
	{
		var session = new ParkingSessionDocument(DateTimeOffset.UtcNow.AddMinutes(-1), position.Latitude, position.Longitude, null, null, null, null, confirmed);
		var saved = (await SendAsync(harness, HttpMethod.Put, SessionRoute, accessToken, session, tag ?? "*").ConfigureAwait(false)).EnsureSuccessStatusCode();
		return saved.Headers.ETag!.Tag;
	}

	/// <summary>
	/// Reads the occupied spaces of the sample box.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <returns>The spaces.</returns>
	private static async Task<IReadOnlyList<OccupiedSpaceResponse>> ReadAsync(SignInHarness harness, string accessToken)
	{
		var answer = (await SendAsync(harness, HttpMethod.Get, SpacesRoute, accessToken).ConfigureAwait(false)).EnsureSuccessStatusCode();
		return (await answer.Content.ReadFromJsonAsync<OccupiedSpacesResponse>().ConfigureAwait(false))!.Spaces;
	}

	/// <summary>
	/// Asserts that exactly one space is shown, at a position.
	/// </summary>
	/// <param name="spaces">The spaces.</param>
	/// <param name="expected">The position.</param>
	private static void AssertAt(IReadOnlyList<OccupiedSpaceResponse> spaces, GeoPoint expected)
	{
		var space = spaces.Should().ContainSingle().Which;
		space.Latitude.Should().BeApproximately(expected.Latitude, 1e-7);
		space.Longitude.Should().BeApproximately(expected.Longitude, 1e-7);
	}

	/// <summary>
	/// Counts the stored claims.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The number of rows.</returns>
	private static async Task<int> CountAsync(SignInHarness harness)
	{
		using var context = harness.OpenContext();
		return await context.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM occupied_spaces").SingleAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Sends a request.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The method.</param>
	/// <param name="route">The route.</param>
	/// <param name="accessToken">The access token, or <see langword="null"/> for none.</param>
	/// <param name="body">The body, or <see langword="null"/>.</param>
	/// <param name="tag">The condition: a tag to match, a star to create only, or <see langword="null"/> for none.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string route, string? accessToken, object? body = null, string? tag = null)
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

		return harness.Client.SendAsync(request);
	}
	#endregion
}
