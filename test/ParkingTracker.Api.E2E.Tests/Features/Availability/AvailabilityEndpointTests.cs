using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Availability;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of <c>POST /api/v1/availability/events</c> and <c>GET /api/v1/availability</c> (ADR-0045 sections 3, 4 and 7)
///              on the real API composition and a real PostGIS server: 401, 503 while the feature is off, 403 without consent, 400 for an
///              unknown kind or segment, 202 whether the event is counted or not, the 429 of the 21st event in an hour, the bucket that
///              is raised, the entity tag and the 304, an answer that holds no count, the empty answer while the feature is off, the
///              consent that an older phone leaves alone, the erasure of the consent with the account, and a log that holds neither a body nor a segment.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AvailabilityEndpointTests
{
	#region Constants
	/// <summary>
	/// The route of the events.
	/// </summary>
	private const string EventsRoute = "/api/v1/availability/events";

	/// <summary>
	/// The route of the published state, with a box that is within the limit.
	/// </summary>
	private const string StateRoute = "/api/v1/availability?bbox=4.35,50.82,4.40,50.86";

	/// <summary>
	/// The route of the preferences.
	/// </summary>
	private const string PreferencesRoute = "/api/v1/me/preferences";

	/// <summary>
	/// The Google subject the tests sign in with.
	/// </summary>
	private const string Subject = "google-subject-availability";

	/// <summary>
	/// The key of the segment the tests send events for.
	/// </summary>
	private const string SegmentKey = "00000000000000ab";

	/// <summary>
	/// The header that carries the version of the app.
	/// </summary>
	private const string VersionHeader = "X-App-Version";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AvailabilityEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Event Refusal Tests
	/// <summary>
	/// Verifies that an event without an access token is 401.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_WithoutAccessToken_ShouldAnswer401()
	{
		await using var harness = await StartAsync(enabled: true);

		(await PostAsync(harness, null, "Left", SegmentKey)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	/// <summary>
	/// Verifies that an event while the feature is off is 503 and counts nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_WhileTheFeatureIsOff_ShouldAnswer503()
	{
		await using var harness = await StartAsync(enabled: false);
		var device = await harness.SignInAsync(Subject);

		var response = await PostAsync(harness, device.AccessToken, "Left", SegmentKey);

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		(await CountCountersAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that an account that did not consent is 403, and that it is 202 again once it does.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_WithoutConsent_ShouldAnswer403()
	{
		await using var harness = await StartAsync(enabled: true);
		var device = await harness.SignInAsync(Subject);
		await SeedSegmentAsync(harness);

		var refused = await PostAsync(harness, device.AccessToken, "Left", SegmentKey);
		await ConsentAsync(harness, device.AccessToken);
		var accepted = await PostAsync(harness, device.AccessToken, "Left", SegmentKey);

		refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
		accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
	}

	/// <summary>
	/// Verifies that an unknown kind or an unknown segment is 400 with a problem type of its own, and counts nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_UnknownKindOrSegment_ShouldAnswer400()
	{
		await using var harness = await StartAsync(enabled: true);
		var device = await harness.SignInAsync(Subject);
		await SeedSegmentAsync(harness);
		await ConsentAsync(harness, device.AccessToken);

		var kind = await PostAsync(harness, device.AccessToken, "Arrived", SegmentKey);
		var segment = await PostAsync(harness, device.AccessToken, "Left", "ffffffffffffffff");

		kind.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		segment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		using var problem = JsonDocument.Parse(await kind.Content.ReadAsStringAsync());
		problem.RootElement.GetProperty("type").GetString().Should().Be("Availability.Kind.Unsupported");
		(await CountCountersAsync(harness)).Should().Be(0);
	}
	#endregion

	#region Event Acceptance Tests
	/// <summary>
	/// Verifies that an event of an old account with a current app is 202 without a body and raises the counter of the bucket of the moment,
	/// and that the same event repeated is 202 and raises nothing more.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_FromAnEligibleAccount_ShouldAnswer202AndRaiseTheBucketOnce()
	{
		await using var harness = await StartAsync(enabled: true);
		var device = await harness.SignInAsync(Subject);
		await SeedSegmentAsync(harness);
		await ConsentAsync(harness, device.AccessToken);
		await AgeAccountsAsync(harness);

		var first = await PostAsync(harness, device.AccessToken, "Left", SegmentKey);
		var repeat = await PostAsync(harness, device.AccessToken, "Left", SegmentKey);

		first.StatusCode.Should().Be(HttpStatusCode.Accepted);
		(await first.Content.ReadAsStringAsync()).Should().BeEmpty();
		repeat.StatusCode.Should().Be(HttpStatusCode.Accepted);
		(await repeat.Content.ReadAsStringAsync()).Should().BeEmpty("a repeat is not told apart from a count");
		await using var context = harness.OpenContext();
		var rows = await context.Database.SqlQuery<int>($"SELECT \"left\" AS \"Value\" FROM availability_counts WHERE segment_key = {SegmentKey}").ToListAsync();
		rows.Should().Equal(1);
		(await context.Database.SqlQuery<int>($"SELECT events_received AS \"Value\" FROM availability_daily_totals").ToListAsync()).Should().Equal(2);
	}

	/// <summary>
	/// Verifies that an account younger than seven days, an app below the minimum and a request without a version are all answered 202 and counted nowhere.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_FromAYoungAccountOrAnOldApp_ShouldAnswer202AndCountNothing()
	{
		await using var harness = await StartAsync(enabled: true, minimumAppVersion: "1.0.5");
		var device = await harness.SignInAsync(Subject);
		await SeedSegmentAsync(harness);
		await ConsentAsync(harness, device.AccessToken);

		var young = await PostAsync(harness, device.AccessToken, "Left", SegmentKey);
		await AgeAccountsAsync(harness);
		var oldApp = await PostAsync(harness, device.AccessToken, "Left", SegmentKey, "1.0.4");
		var noVersion = await PostAsync(harness, device.AccessToken, "Parked", SegmentKey, appVersion: null);

		young.StatusCode.Should().Be(HttpStatusCode.Accepted);
		oldApp.StatusCode.Should().Be(HttpStatusCode.Accepted);
		noVersion.StatusCode.Should().Be(HttpStatusCode.Accepted);
		(await CountCountersAsync(harness)).Should().Be(0);
	}

	/// <summary>
	/// Verifies that the 21st event of an account in an hour is 429 and the 20th is not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_TwentyFirstInAnHour_ShouldAnswer429()
	{
		await using var harness = await StartAsync(enabled: true);
		var device = await harness.SignInAsync(Subject);
		await SeedSegmentAsync(harness);
		await ConsentAsync(harness, device.AccessToken);

		var statuses = new List<HttpStatusCode>();
		for (var index = 0; index < 21; index++)
		{
			statuses.Add((await PostAsync(harness, device.AccessToken, "Left", SegmentKey)).StatusCode);
		}

		statuses.Take(20).Should().OnlyContain(status => status == HttpStatusCode.Accepted);
		statuses[20].Should().Be(HttpStatusCode.TooManyRequests);
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that the answer is empty while the feature is off, and still 200.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WhileTheFeatureIsOff_ShouldAnswer200WithNothing()
	{
		await using var harness = await StartAsync(enabled: false);
		var device = await harness.SignInAsync(Subject);

		var response = await GetAsync(harness, device.AccessToken, etag: null);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		var body = (await response.Content.ReadFromJsonAsync<AvailabilityResponse>())!;
		body.EnabledAreas.Should().BeEmpty();
		body.Available.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a published state is answered with a strong tag, a minute of private caching, no count and no area outside the box, that the
	/// same tag gets 304, and that a call without a token is 401 and a bad box 400.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_WithAPublishedState_ShouldAnswerTheSegmentsWithATagAndNoCount()
	{
		await using var harness = await StartAsync(enabled: true, touchedArea: "ixelles");
		var device = await harness.SignInAsync(Subject);
		Publish(harness, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["ixelles"] = [SegmentKey], ["uccle"] = ["00000000000000cd"] });

		var response = await GetAsync(harness, device.AccessToken, etag: null);
		var tag = response.Headers.ETag!.Tag;
		var notModified = await GetAsync(harness, device.AccessToken, tag);
		var unauthenticated = await GetAsync(harness, null, etag: null);
		using var badBox = new HttpRequestMessage(HttpMethod.Get, "/api/v1/availability?bbox=nope");
		badBox.Headers.Authorization = new AuthenticationHeaderValue("Bearer", device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Headers.CacheControl!.ToString().Should().Be("max-age=60, private");
		response.Headers.ETag.IsWeak.Should().BeFalse();
		var text = await response.Content.ReadAsStringAsync();
		using var document = JsonDocument.Parse(text);
		document.RootElement.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo("asOf", "enabledAreas", "available");
		document.RootElement.GetProperty("available").EnumerateArray().Select(item => item.GetString()).Should().Equal(SegmentKey);
		text.Should().NotContainEquivalentOf("count").And.NotContain("parked").And.NotContain("left");
		notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);
		unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await harness.Client.SendAsync(badBox)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}
	#endregion

	#region Consent Tests
	/// <summary>
	/// Verifies that a write of the language alone, as an older phone sends it, neither gives nor withdraws the consent, that withdrawing keeps
	/// the day and the version, and that erasing the account removes the preferences with the consent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Preferences_OlderPhoneWithdrawalAndErasure_ShouldKeepTheConsentRecordAsDecided()
	{
		await using var harness = await StartAsync(enabled: true);
		var device = await harness.SignInAsync(Subject);
		await ConsentAsync(harness, device.AccessToken);

		_ = (await PutPreferencesAsync(harness, device.AccessToken, new PreferencesDocument("nl"))).EnsureSuccessStatusCode();
		var afterOlderPhone = await ReadPreferencesAsync(harness, device.AccessToken);
		_ = (await PutPreferencesAsync(harness, device.AccessToken, new PreferencesDocument(null, ShareAvailability: false))).EnsureSuccessStatusCode();
		var afterWithdrawal = await ReadPreferencesAsync(harness, device.AccessToken);
		var refused = await PutPreferencesAsync(harness, device.AccessToken, new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: " "));
		(await harness.DeleteAccountAsync(device.AccessToken)).StatusCode.Should().Be(HttpStatusCode.NoContent);

		afterOlderPhone.ShareAvailability.Should().BeTrue();
		afterOlderPhone.AvailabilityNoticeVersion.Should().Be("v1");
		afterWithdrawal.ShareAvailability.Should().BeFalse();
		afterWithdrawal.AvailabilityNoticeVersion.Should().Be("v1");
		afterWithdrawal.ShareAvailabilitySince.Should().NotBeNull();
		refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		await using var context = harness.OpenContext();
		(await context.Set<AccountPreferences>().CountAsync()).Should().Be(0);
	}
	#endregion

	#region Log Tests
	/// <summary>
	/// Verifies that handling events, counted or refused, writes no log line that holds the segment, the kind or the body.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PostEvent_ShouldLogNeitherTheSegmentNorTheBody()
	{
		await using var harness = await StartAsync(enabled: true);
		var device = await harness.SignInAsync(Subject);
		await SeedSegmentAsync(harness);
		await ConsentAsync(harness, device.AccessToken);
		await AgeAccountsAsync(harness);

		_ = await PostAsync(harness, device.AccessToken, "Left", SegmentKey);
		_ = await PostAsync(harness, device.AccessToken, "Arrived", SegmentKey);
		_ = await PostAsync(harness, device.AccessToken, "Left", "ffffffffffffffff");

		var lines = harness.Factory.Log.Lines.ToArray();
		lines.Should().NotBeEmpty();
		lines.Should().NotContain(line => line.Contains(SegmentKey, StringComparison.OrdinalIgnoreCase) || line.Contains("ffffffffffffffff", StringComparison.OrdinalIgnoreCase));
		lines.Where(line => line.Contains("availability", StringComparison.OrdinalIgnoreCase)).Should().NotContain(line => line.Contains("\"kind\"", StringComparison.OrdinalIgnoreCase) || line.Contains("Arrived", StringComparison.Ordinal));
	}
	#endregion

	#region Client Config Tests
	/// <summary>
	/// Verifies that the client configuration says whether the feature is on.
	/// </summary>
	/// <param name="enabled">Whether the feature is on.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task GetClientConfig_ShouldSayWhetherAvailabilityIsOn(bool enabled)
	{
		await using var harness = await StartAsync(enabled);
		var device = await harness.SignInAsync(Subject);
		using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/client-config");
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", device.AccessToken);

		var response = await harness.Client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		document.RootElement.GetProperty("availability").GetBoolean().Should().Be(enabled);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the API with the feature on or off.
	/// </summary>
	/// <param name="enabled">Whether the feature is on.</param>
	/// <param name="minimumAppVersion">The minimum app version of the client configuration, which is also the one that counts.</param>
	/// <param name="touchedArea">The area that every box touches, or <see langword="null"/> to keep the real reader.</param>
	/// <returns>The harness.</returns>
	private Task<SignInHarness> StartAsync(bool enabled, string minimumAppVersion = "1.0.0", string? touchedArea = null)
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["Availability:Enabled"] = enabled ? "true" : "false",
			["ClientConfig:MinimumAppVersion"] = minimumAppVersion,
			["ClientConfig:LatestAppVersion"] = "9.9.9",
			["ClientConfig:PreviousMinimumAppVersion"] = "0.0.0", // the production file dates its change; a date long past makes the minimum apply now
			["ClientConfig:MinimumAppVersionEffectiveOn"] = "2000-01-01",
		};
		return SignInHarness.StartAsync(server, settings: settings, configureServices: services =>
		{
			if (touchedArea is null)
			{
				return;
			}

			var reader = Substitute.For<IPublishedDataReader>();
			_ = reader.ReadTouchedAreasAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(new TouchedAreas(null, [AreaCode.Create(touchedArea).Value]));
			services.RemoveAll<IPublishedDataReader>();
			_ = services.AddSingleton(reader);
		});
	}

	/// <summary>
	/// Puts a state in the memory of the API, valid for the rest of the current bucket and a little more.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="byArea">The segments of each area.</param>
	private static void Publish(SignInHarness harness, Dictionary<string, IReadOnlyList<string>> byArea)
	{
		var now = DateTimeOffset.UtcNow;
		harness.Factory.Services.GetRequiredService<IPublishedAvailability>().Publish(new PublishedAvailability(now.AddMinutes(-1), now.AddMinutes(5), byArea));
	}

	/// <summary>
	/// Stores the segment the tests send events for.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>A task that completes when the row is stored.</returns>
	private static async Task SeedSegmentAsync(SignInHarness harness)
	{
		using var context = harness.OpenContext();
		_ = await context.Database.ExecuteSqlAsync($"INSERT INTO availability_segments (segment_key, area_code, french_street, dutch_street, geometry, enabled) VALUES ({SegmentKey}, 'ixelles', 'Rue Faider', 'Rue Faider', ST_GeomFromText('MULTIPOLYGON(((0 0, 10 0, 10 10, 0 0)))', 3857), true)").ConfigureAwait(false);
	}

	/// <summary>
	/// Makes every account older than seven days.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>A task that completes when the accounts are updated.</returns>
	private static async Task AgeAccountsAsync(SignInHarness harness)
	{
		using var context = harness.OpenContext();
		_ = await context.Database.ExecuteSqlAsync($"UPDATE user_accounts SET \"CreatedOn\" = current_date - 30").ConfigureAwait(false);
	}

	/// <summary>
	/// Gives the consent to share availability, as the phone does after it shows the notice.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <returns>A task that completes when the consent is stored.</returns>
	private static async Task ConsentAsync(SignInHarness harness, string accessToken)
	{
		_ = (await PutPreferencesAsync(harness, accessToken, new PreferencesDocument(null, ShareAvailability: true, AvailabilityNoticeVersion: "v1")).ConfigureAwait(false)).EnsureSuccessStatusCode();
	}

	/// <summary>
	/// Writes the preferences.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <param name="document">The document.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> PutPreferencesAsync(SignInHarness harness, string accessToken, PreferencesDocument document)
	{
		var request = new HttpRequestMessage(HttpMethod.Put, PreferencesRoute) { Content = JsonContent.Create(document) };
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		return harness.Client.SendAsync(request);
	}

	/// <summary>
	/// Reads the preferences.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token.</param>
	/// <returns>The document.</returns>
	private static async Task<PreferencesDocument> ReadPreferencesAsync(SignInHarness harness, string accessToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, PreferencesRoute);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		var response = await harness.Client.SendAsync(request).ConfigureAwait(false);
		return (await response.Content.ReadFromJsonAsync<PreferencesDocument>().ConfigureAwait(false))!;
	}

	/// <summary>
	/// Sends an event.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token, or <see langword="null"/> for none.</param>
	/// <param name="kind">The kind.</param>
	/// <param name="segment">The segment.</param>
	/// <param name="appVersion">The version header, or <see langword="null"/> for none.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> PostAsync(SignInHarness harness, string? accessToken, string kind, string segment, string? appVersion = "1.0.9")
	{
		var request = new HttpRequestMessage(HttpMethod.Post, EventsRoute) { Content = JsonContent.Create(new AvailabilityEventRequest(kind, segment)) };
		if (accessToken is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		}

		if (appVersion is not null)
		{
			request.Headers.Add(VersionHeader, appVersion);
		}

		return harness.Client.SendAsync(request);
	}

	/// <summary>
	/// Reads the published state.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="accessToken">The access token, or <see langword="null"/> for none.</param>
	/// <param name="etag">The tag to send back, or <see langword="null"/>.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> GetAsync(SignInHarness harness, string? accessToken, string? etag)
	{
		var request = new HttpRequestMessage(HttpMethod.Get, StateRoute);
		if (accessToken is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		}

		if (etag is not null)
		{
			request.Headers.TryAddWithoutValidation("If-None-Match", etag);
		}

		return harness.Client.SendAsync(request);
	}

	/// <summary>
	/// Counts the rows of the counters table.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The number of rows.</returns>
	private static async Task<int> CountCountersAsync(SignInHarness harness)
	{
		using var context = harness.OpenContext();
		return await context.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM availability_counts").SingleAsync().ConfigureAwait(false);
	}
	#endregion
}
