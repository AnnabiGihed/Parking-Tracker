using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of <c>GET</c> and <c>PUT /api/v1/me/preferences</c> (ADR-0044) on the real API composition and a real
///              PostGIS server: 401 without an access token, a null language before anything is stored, the round trip of a language,
///              the last write winning, 400 with the language error code for a language that is not offered, the isolation of
///              accounts, and the erasure of the preferences with the account.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class PreferencesEndpointTests
{
	#region Constants
	/// <summary>
	/// The route of the preferences endpoint.
	/// </summary>
	private const string PreferencesRoute = "/api/v1/me/preferences";

	/// <summary>
	/// The Google subject the tests sign in with.
	/// </summary>
	private const string Subject = "google-subject-preferences";

	/// <summary>
	/// The Google subject of a second user.
	/// </summary>
	private const string OtherSubject = "google-subject-preferences-other";

	/// <summary>
	/// The media type of a problem document.
	/// </summary>
	private const string ProblemMediaType = "application/problem+json";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PreferencesEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public PreferencesEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Access Tests
	/// <summary>
	/// Verifies that both endpoints answer 401 without an access token and that nothing is stored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Preferences_WithoutAccessToken_ShouldAnswer401()
	{
		await using var harness = await SignInHarness.StartAsync(server);

		var read = await SendAsync(harness, HttpMethod.Get, null);
		var write = await SendAsync(harness, HttpMethod.Put, null, new PreferencesDocument("fr"));

		read.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		write.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		await using var context = harness.OpenContext();
		(await context.Set<AccountPreferences>().CountAsync()).Should().Be(0);
	}

	/// <summary>
	/// Verifies that the preferences of another account are not visible and that its write does not change mine.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Preferences_OfAnotherAccount_ShouldNotBeVisible()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var mine = await harness.SignInAsync(Subject);
		var other = await harness.SignInAsync(OtherSubject);
		_ = (await SendAsync(harness, HttpMethod.Put, mine.AccessToken, new PreferencesDocument("fr"))).EnsureSuccessStatusCode();

		var read = await SendAsync(harness, HttpMethod.Get, other.AccessToken);
		_ = (await SendAsync(harness, HttpMethod.Put, other.AccessToken, new PreferencesDocument("nl"))).EnsureSuccessStatusCode();

		(await ReadLanguageAsync(read)).Should().BeNull();
		(await ReadLanguageAsync(await SendAsync(harness, HttpMethod.Get, mine.AccessToken))).Should().Be("fr");
	}
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that an account that never chose gets 200 with a null language.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_NothingStored_ShouldAnswer200WithNullLanguage()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await SendAsync(harness, HttpMethod.Get, device.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		(await ReadLanguageAsync(response)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a written language is read back, and that a second write replaces it (last write wins).
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Put_ThenGet_ShouldRoundTripAndTheLastWriteWins()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var first = await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument("fr"));
		var afterFirst = await ReadLanguageAsync(await SendAsync(harness, HttpMethod.Get, device.AccessToken));
		var second = await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument("NL"));
		var afterSecond = await ReadLanguageAsync(await SendAsync(harness, HttpMethod.Get, device.AccessToken));

		first.StatusCode.Should().Be(HttpStatusCode.NoContent);
		second.StatusCode.Should().Be(HttpStatusCode.NoContent);
		afterFirst.Should().Be("fr");
		afterSecond.Should().Be("nl");
		await using var context = harness.OpenContext();
		(await context.Set<AccountPreferences>().CountAsync()).Should().Be(1);
	}

	/// <summary>
	/// Verifies that the appearance, the navigation app and the map layers are stored field by field: a field that is null stays as it
	/// is, a field that is sent replaces the stored one, and a value that is not offered is 400 with its own code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Put_WithTheOtherPreferences_ShouldMergeFieldByField()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);
		var layers = new MapLayersDocument(true, false, true, false, true);

		_ = (await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument("fr", "Dark", "Waze", layers))).EnsureSuccessStatusCode();
		_ = (await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument(null, "Light"))).EnsureSuccessStatusCode();
		var read = await SendAsync(harness, HttpMethod.Get, device.AccessToken);
		var badAppearance = await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument(null, "Purple"));
		var badNavigation = await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument(null, null, "Paper"));

		var stored = (await read.Content.ReadFromJsonAsync<PreferencesDocument>())!;
		stored.Language.Should().Be("fr");
		stored.Appearance.Should().Be("Light");
		stored.NavigationApp.Should().Be("Waze");
		stored.MapLayers.Should().Be(layers);
		badAppearance.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		badNavigation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		using var problem = JsonDocument.Parse(await badAppearance.Content.ReadAsStringAsync());
		problem.RootElement.GetProperty("type").GetString().Should().Be("Account.Appearance.Unsupported");
	}
	#endregion

	#region Validation Tests
	/// <summary>
	/// Verifies that a language that is not offered is 400 with the language error code as the problem type, and stores nothing.
	/// </summary>
	/// <param name="language">The language to write.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("de")]
	[InlineData("")]
	[InlineData(null)]
	public async Task Put_UnsupportedLanguage_ShouldAnswer400WithTheLanguageCode(string? language)
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);

		var response = await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument(language));

		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		response.Content.Headers.ContentType?.MediaType.Should().Be(ProblemMediaType);
		using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		problem.RootElement.GetProperty("type").GetString().Should().Be("Account.Language.Unsupported");
		await using var context = harness.OpenContext();
		(await context.Set<AccountPreferences>().CountAsync()).Should().Be(0);
	}
	#endregion

	#region Erasure Tests
	/// <summary>
	/// Verifies that erasing the account removes its preferences.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EraseAccount_ShouldRemoveThePreferences()
	{
		await using var harness = await SignInHarness.StartAsync(server);
		var device = await harness.SignInAsync(Subject);
		_ = (await SendAsync(harness, HttpMethod.Put, device.AccessToken, new PreferencesDocument("fr"))).EnsureSuccessStatusCode();

		(await harness.DeleteAccountAsync(device.AccessToken)).StatusCode.Should().Be(HttpStatusCode.NoContent);

		(await SendAsync(harness, HttpMethod.Get, device.AccessToken)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		await using var context = harness.OpenContext();
		(await context.Set<AccountPreferences>().CountAsync()).Should().Be(0);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the language of a preferences answer.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <returns>The language, or <see langword="null"/> when none is stored.</returns>
	private static async Task<string?> ReadLanguageAsync(HttpResponseMessage response)
	{
		var document = await response.Content.ReadFromJsonAsync<PreferencesDocument>().ConfigureAwait(false);
		return document!.Language;
	}

	/// <summary>
	/// Sends a request to the preferences endpoint.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The method.</param>
	/// <param name="accessToken">The access token, or <see langword="null"/> for none.</param>
	/// <param name="document">The body of a write.</param>
	/// <returns>The answer.</returns>
	private static Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string? accessToken, PreferencesDocument? document = null)
	{
		var request = new HttpRequestMessage(method, PreferencesRoute);
		if (accessToken is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		}

		if (document is not null)
		{
			request.Content = JsonContent.Create(document);
		}

		return harness.Client.SendAsync(request);
	}
	#endregion
}
