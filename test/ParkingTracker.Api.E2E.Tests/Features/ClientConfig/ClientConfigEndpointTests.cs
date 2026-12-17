using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Contracts.Features.ClientConfig;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of <c>GET /api/v1/client-config</c> on a real database: 401 without a token, the mode <c>Api</c> for
///              every account, also when the settings still hold the removed modes <c>Upstream</c> and <c>ApiWithUpstreamFallback</c> (the API
///              starts and ignores them), for an erased account and for a <c>sub</c> that is no account identifier, the caching headers, and
///              the maximum ages that equal the freshness policy.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ClientConfigEndpointTests
{
	#region Constants
	/// <summary>
	/// The route of the endpoint.
	/// </summary>
	private const string Route = "/api/v1/client-config";

	/// <summary>
	/// The Google subject on the admin allow-list.
	/// </summary>
	private const string OwnerSubject = "google-owner-1";

	/// <summary>
	/// The Google subject of a driver.
	/// </summary>
	private const string DriverSubject = "google-driver-1";

	/// <summary>
	/// The one mode the server answers.
	/// </summary>
	private const string ExpectedMode = "Api";

	/// <summary>
	/// A removed mode that the settings of an older deployment may still hold for every account.
	/// </summary>
	private const string RemovedMode = "Upstream";

	/// <summary>
	/// A removed mode that the settings of an older deployment may still hold for the owner.
	/// </summary>
	private const string RemovedOwnerMode = "ApiWithUpstreamFallback";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ClientConfigEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ClientConfigEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the endpoint answers 401 without a token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_NoToken_ShouldAnswer401()
	{
		await using var harness = await StartAsync();

		var response = await GetAsync(harness, token: null);

		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	/// <summary>
	/// Verifies that an account that is not on the allow-list gets Api and the minimum version.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_OrdinaryAccountWithRemovedModes_ShouldAnswerTheExpectedMode()
	{
		await using var harness = await StartAsync();
		var driver = await harness.SignInAsync(DriverSubject);

		var response = await GetAsync(harness, driver.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		var config = (await response.Content.ReadFromJsonAsync<ClientConfigResponse>())!;
		config.DataSourceMode.Should().Be(ExpectedMode);
		config.MinimumAppVersion.Should().Be("1.0.5");
		config.AccountResources.Should().BeTrue("this server holds the card, the places and the parking session");
	}

	/// <summary>
	/// Verifies that a dated minimum is not answered before its day: the previous minimum is, so no phone is locked out early.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_BeforeTheDateOfTheMinimum_ShouldAnswerThePreviousMinimum()
	{
		var settings = Settings();
		settings["ClientConfig:PreviousMinimumAppVersion"] = "1.0.2";
		settings["ClientConfig:MinimumAppVersionEffectiveOn"] = "2999-01-01";
		await using var harness = await SignInHarness.StartAsync(server, settings: settings);
		var driver = await harness.SignInAsync(DriverSubject);

		var response = await GetAsync(harness, driver.AccessToken);

		(await response.Content.ReadFromJsonAsync<ClientConfigResponse>())!.MinimumAppVersion.Should().Be("1.0.2");
	}

	/// <summary>
	/// Verifies that a dated minimum is answered once its day has come.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_FromTheDateOfTheMinimum_ShouldAnswerTheMinimum()
	{
		var settings = Settings();
		settings["ClientConfig:PreviousMinimumAppVersion"] = "1.0.2";
		settings["ClientConfig:MinimumAppVersionEffectiveOn"] = "2000-01-01";
		await using var harness = await SignInHarness.StartAsync(server, settings: settings);
		var driver = await harness.SignInAsync(DriverSubject);

		var response = await GetAsync(harness, driver.AccessToken);

		(await response.Content.ReadFromJsonAsync<ClientConfigResponse>())!.MinimumAppVersion.Should().Be("1.0.5");
	}

	/// <summary>
	/// Verifies that an account on the allow-list gets <c>Api</c> although the settings still hold a removed owner mode.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_AllowListedAccountWithARemovedOwnerMode_ShouldAnswerApi()
	{
		await using var harness = await StartAsync();
		var owner = await harness.SignInAsync(OwnerSubject);

		var response = await GetAsync(harness, owner.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		(await response.Content.ReadFromJsonAsync<ClientConfigResponse>())!.DataSourceMode.Should().Be(ExpectedMode);
	}

	/// <summary>
	/// Verifies that settings that hold no mode at all answer <c>Api</c>.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_WithoutAnyModeSetting_ShouldAnswerApi()
	{
		var settings = Settings();
		settings["ClientConfig:DataSourceMode"] = null;
		settings["ClientConfig:OwnerDataSourceMode"] = null;
		await using var harness = await SignInHarness.StartAsync(server, settings: settings);
		var driver = await harness.SignInAsync(DriverSubject);

		var response = await GetAsync(harness, driver.AccessToken);

		(await response.Content.ReadFromJsonAsync<ClientConfigResponse>())!.DataSourceMode.Should().Be(ExpectedMode);
	}

	/// <summary>
	/// Verifies that an account that was erased, whose access token still holds, gets Api and not an error.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_ErasedAccountWithAValidToken_ShouldAnswerTheExpectedMode()
	{
		await using var harness = await StartAsync();
		var owner = await harness.SignInAsync(OwnerSubject);
		(await harness.DeleteAccountAsync(owner.AccessToken)).StatusCode.Should().Be(HttpStatusCode.NoContent);

		var response = await GetAsync(harness, owner.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		(await response.Content.ReadFromJsonAsync<ClientConfigResponse>())!.DataSourceMode.Should().Be(ExpectedMode);
	}

	/// <summary>
	/// Verifies that a validly signed token whose <c>sub</c> is no account identifier gets Api and not an error.
	/// </summary>
	/// <param name="subject">The subject of the token.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("not-a-guid")]
	[InlineData("00000000-0000-0000-0000-000000000000")]
	[InlineData("6f1c0d6e-0000-4000-8000-000000000001")]
	public async Task GetClientConfig_SubjectThatIsNoKnownAccount_ShouldAnswerTheExpectedMode(string subject)
	{
		await using var harness = await StartAsync();
		using var key = AccessTokenForger.ReadKey(harness.Factory.Secrets.CurrentKeyPem);

		var response = await GetAsync(harness, AccessTokenForger.Create(key, subject));

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		(await response.Content.ReadFromJsonAsync<ClientConfigResponse>())!.DataSourceMode.Should().Be(ExpectedMode);
	}

	/// <summary>
	/// Verifies that the answer is never cached and varies with the token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_SignedIn_ShouldSendThePrivateNoCacheAndVaryHeaders()
	{
		await using var harness = await StartAsync();
		var driver = await harness.SignInAsync(DriverSubject);

		var response = await GetAsync(harness, driver.AccessToken);

		response.Headers.CacheControl!.Private.Should().BeTrue();
		response.Headers.CacheControl.NoCache.Should().BeTrue();
		response.Headers.Vary.Should().Contain("Authorization");
	}

	/// <summary>
	/// Verifies that the maximum ages are the seconds of the default freshness policy, one per source.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetClientConfig_SignedIn_ShouldAnswerTheMaximumAgesOfThePolicy()
	{
		await using var harness = await StartAsync();
		var driver = await harness.SignInAsync(DriverSubject);

		var config = (await (await GetAsync(harness, driver.AccessToken)).Content.ReadFromJsonAsync<ClientConfigResponse>())!;

		var expected = FreshnessPolicy.Default.MaximumAges.ToDictionary(pair => pair.Key.ToString(), pair => (int)pair.Value.TotalSeconds, StringComparer.Ordinal);
		config.MaximumAges.Should().BeEquivalentTo(expected);
		config.MaximumAges.Keys.Should().BeEquivalentTo(Enum.GetNames<SourceKind>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the settings of the tests: the owner on the allow-list, the removed modes an older deployment still holds and a minimum version below the latest one.
	/// </summary>
	/// <returns>The settings.</returns>
	private static Dictionary<string, string?> Settings()
	{
		return new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["Admin:Subjects"] = OwnerSubject,
			["ClientConfig:DataSourceMode"] = RemovedMode,
			["ClientConfig:OwnerDataSourceMode"] = RemovedOwnerMode,
			["ClientConfig:MinimumAppVersion"] = "1.0.5",
			["ClientConfig:PreviousMinimumAppVersion"] = "0.0.0",
			["ClientConfig:MinimumAppVersionEffectiveOn"] = null,
			["ClientConfig:LatestAppVersion"] = "1.0.9",
		};
	}

	/// <summary>
	/// Starts the host with the owner on the allow-list.
	/// </summary>
	/// <returns>The harness.</returns>
	private Task<SignInHarness> StartAsync()
	{
		return SignInHarness.StartAsync(server, settings: Settings());
	}

	/// <summary>
	/// Reads the endpoint, with a bearer token when there is one.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="token">The access token, or <see langword="null"/>.</param>
	/// <returns>The response.</returns>
	private static async Task<HttpResponseMessage> GetAsync(SignInHarness harness, string? token)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, Route);
		if (token is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		}

		return await harness.Client.SendAsync(request).ConfigureAwait(false);
	}
	#endregion
}
