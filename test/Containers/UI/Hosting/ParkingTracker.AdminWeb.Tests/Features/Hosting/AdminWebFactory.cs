using System.Net;
using Hangfire;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using NSubstitute;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Authentication.AllowList;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Sessions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Starts the real admin composition in memory for one test, in the environment and with the settings the test names. Every
///              setting the host reads is set explicitly, so a variable on the developer machine never reaches the test. Google is a
///              <see cref="FakeGoogle"/> (discovery document and token endpoint), the API's session endpoints are a substitute that the
///              test can read and change, and the allow-list is a <see cref="MutableAllowList"/>. The two test endpoints of
///              <see cref="TestEndpointsFilter"/> are added in front of the pipeline.
/// </summary>
public sealed class AdminWebFactory : WebApplicationFactory<Program>
{
	#region Constants
	/// <summary>
	/// The proxy key the tests configure.
	/// </summary>
	public const string ProxyKey = "test-proxy-key";

	/// <summary>
	/// The client ID of the admin web client.
	/// </summary>
	public const string ClientId = "admin-web-client.apps.googleusercontent.com";

	/// <summary>
	/// The subject of the admin the tests list.
	/// </summary>
	public const string AdminSubject = "110000000000000000001";

	/// <summary>
	/// The nonce the substitute API hands out.
	/// </summary>
	public const string ChallengeNonce = "nonce-from-the-api";

	/// <summary>
	/// A connection string that names no reachable server, for tests that never touch the storage.
	/// </summary>
	public const string UnreachableConnection = "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1;Command Timeout=1";
	#endregion

	#region Fields
	/// <summary>
	/// The hosting environment.
	/// </summary>
	private readonly string environment;

	/// <summary>
	/// The settings that replace or add to the defaults of the factory; a <see langword="null"/> value leaves the key out.
	/// </summary>
	private readonly IReadOnlyDictionary<string, string?> settings;

	/// <summary>
	/// Changes to the container after the host registered its own.
	/// </summary>
	private readonly Action<IServiceCollection>? configureServices;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the substitute for the session endpoints of the API.
	/// </summary>
	public ISessionApi Sessions { get; } = Substitute.For<ISessionApi>();

	/// <summary>
	/// Gets the substitute for the preferences endpoint of the API; by default no language is stored and a save works.
	/// </summary>
	public IPreferencesApi Preferences { get; } = Substitute.For<IPreferencesApi>();

	/// <summary>
	/// Gets the allow-list the host reads.
	/// </summary>
	public MutableAllowList AllowList { get; } = new();

	/// <summary>
	/// Gets the stand-in for Google.
	/// </summary>
	public FakeGoogle Google { get; } = new();

	/// <summary>
	/// Gets the server-side session store of the host.
	/// </summary>
	public IAdminSessionStore Store => Services.GetRequiredService<IAdminSessionStore>();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes static members of the <see cref="AdminWebFactory"/> class.
	/// </summary>
	static AdminWebFactory()
	{
		// Hangfire builds its filter providers once per process and keeps the logger factory of the host that was alive at that time;
		// touching it before the first host starts keeps a later test from meeting a disposed factory.
		_ = GlobalJobFilters.Filters;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AdminWebFactory"/> class.
	/// </summary>
	/// <param name="environment">The hosting environment, Production unless a test says otherwise.</param>
	/// <param name="settings">Settings that replace the defaults; a <see langword="null"/> value leaves a key out.</param>
	/// <param name="configureServices">Changes to the container after the host registered its own.</param>
	public AdminWebFactory(string environment = "Production", IReadOnlyDictionary<string, string?>? settings = null, Action<IServiceCollection>? configureServices = null)
	{
		this.environment = environment;
		this.settings = settings ?? new Dictionary<string, string?>(StringComparer.Ordinal);
		this.configureServices = configureServices;
		Sessions.CreateChallengeAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
			.Returns(_ => Result.Success(new SignInChallengeResponse(ChallengeNonce, DateTimeOffset.UtcNow.AddMinutes(5))));
		Sessions.ExchangeAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
			.Returns(_ => Result.Success(new SessionResponse("access-1", DateTimeOffset.UtcNow.AddMinutes(15), "refresh-1")));
		Sessions.RefreshAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
			.Returns(_ => Result.Success(new SessionResponse("access-2", DateTimeOffset.UtcNow.AddMinutes(15), "refresh-2")));
		Sessions.RevokeCurrentAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		Preferences.GetAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(_ => Result.Success(new PreferencesDocument(null)));
		Preferences.SaveLanguageAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		AllowList.Add(AdminSubject);
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates a client for the site on its HTTPS address, which keeps cookies and follows no redirect.
	/// </summary>
	/// <returns>The client.</returns>
	public HttpClient CreateSiteClient()
	{
		return CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
	}

	/// <summary>
	/// Starts a session in the store and signs the client in with the real cookie scheme.
	/// </summary>
	/// <param name="client">The client that keeps the cookie.</param>
	/// <param name="subject">The Google subject of the signed-in account.</param>
	/// <returns>The id of the session that was started.</returns>
	public async Task<string> SignInAsync(HttpClient client, string subject = AdminSubject)
	{
		ArgumentNullException.ThrowIfNull(client);
		var sessionId = Store.Create(new SessionResponse("access-1", DateTimeOffset.UtcNow.AddMinutes(15), "refresh-1"));
		using var response = await client.GetAsync(new Uri($"{TestEndpointsFilter.SignInPath}?sub={Uri.EscapeDataString(subject)}&sid={Uri.EscapeDataString(sessionId)}", UriKind.Relative)).ConfigureAwait(false);
		response.StatusCode.Should().Be(HttpStatusCode.NoContent);
		return sessionId;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		_ = builder.UseEnvironment(environment);
		var values = new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["ReverseProxy:Key"] = ProxyKey,
			["Authentication:Google:ClientId"] = ClientId,
			["Authentication:Google:ClientSecret"] = "test-client-secret",
			["ConnectionStrings:Hangfire"] = UnreachableConnection,
			["AdminApi:BaseAddress"] = "http://parking-api.test:8080/",
			["Admin:Subjects"] = string.Empty,
		};
		foreach (var (key, value) in settings)
		{
			values[key] = value;
		}

		foreach (var (key, value) in values)
		{
			if (value is not null)
			{
				_ = builder.UseSetting(key, value);
			}
		}

		_ = builder.ConfigureTestServices(services =>
		{
			services.RemoveAll<ISessionApi>();
			_ = services.AddSingleton(Sessions);
			services.RemoveAll<IPreferencesApi>();
			_ = services.AddSingleton(Preferences);
			services.RemoveAll<IAdminAllowList>();
			_ = services.AddSingleton<IAdminAllowList>(AllowList);
			_ = services.AddSingleton<IStartupFilter, TestEndpointsFilter>();
			_ = services.PostConfigure<OpenIdConnectOptions>(AdminAuthenticationExtensions.GoogleSchemeName, options =>
			{
				options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(Google.CreateConfiguration());
				options.Backchannel = new HttpClient(Google);
			});
			configureServices?.Invoke(services);
		});
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Google.Dispose();
		}

		base.Dispose(disposing);
	}
	#endregion
}
