using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ParkingTracker.ApiService.Features.Authentication.Admin;
using ParkingTracker.ApiService.Features.Authentication.GoogleSignIn;
using ParkingTracker.ApiService.Features.Authentication.Tokens;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Application.Abstractions;
using Pivot.Framework.Authentication.Google.Mobile;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Registers the sign-in of the API (ADR-0014): the settings with their start-up checks, the ports of the sign-in
///              (access token issuer, subject hasher), the Google sign-in of Pivot over the challenge table (ADR-0051), JWT bearer
///              authentication against the own keys, the fallback policy that requires an authenticated user on every endpoint that does not allow anonymous access, and
///              Pivot current-user contracts from the <c>sub</c> claim, the admin allow-list and the <c>AdminOnly</c> policy: an
///              authenticated caller with the admin role whose account is still on the allow-list (ADR-0037), and the
///              <c>CityDocumentsCourier</c> policy, which asks for the allow-list without the role (ADR-0053).
/// </summary>
public static class AuthenticationExtensions
{
	#region Constants
	/// <summary>
	/// The name of the authorization policy of the admin endpoints.
	/// </summary>
	public const string AdminPolicyName = "AdminOnly";

	/// <summary>
	/// The name of the authorization policy of the City document delivery (ADR-0053): an account on the admin allow-list, whatever
	/// the role of its session.
	/// </summary>
	public const string CityDocumentsCourierPolicyName = "CityDocumentsCourier";

	/// <summary>
	/// The client identifier Pivot gets when none is configured. Pivot refuses an empty list while the host is built, before the start-up
	/// checks can name the missing setting, and Development runs without one. Google issues no token for it.
	/// </summary>
	private const string UnconfiguredClient = "google-client-not-configured";
	#endregion

	#region Static Instances
	/// <summary>
	/// The time a sign-in may take between its challenge and its ID token; the API contract promises five minutes.
	/// </summary>
	private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the authentication of the API.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the Authentication, Tokens and Accounts sections.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddParkingAuthentication(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		AddOptions(services, configuration);
		services.TryAddSingleton(TimeProvider.System);
		_ = services.AddHttpClient();
		_ = services.AddSingleton(provider => new SigningKeyRing(provider.GetRequiredService<IOptions<TokenOptions>>().Value.SigningKeys));
		_ = services.AddSingleton<ISubjectHasher, SubjectHasher>();
		_ = services.AddSingleton<AdminAllowList>();
		_ = services.AddSingleton<IAdminSessionPolicy, AdminSessionPolicy>();
		_ = services.AddSingleton<IAccessTokenIssuer, AccessTokenIssuer>();
		AddGoogleSignIn(services, configuration);
		_ = services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ApiJwtBearerConfigurator>();
		_ = services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
		_ = services.AddAuthorization(options =>
		{
			options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
			options.AddPolicy(AdminPolicyName, policy => policy
				.RequireAuthenticatedUser()
				.RequireRole(AccessTokenIssuer.AdminRole)
				.AddRequirements(new AdminAllowListRequirement()));
			options.AddPolicy(CityDocumentsCourierPolicyName, policy => policy
				.RequireAuthenticatedUser()
				.AddRequirements(new AdminAllowListRequirement()));
		});
		_ = services.AddScoped<AdminAllowListCheck>();
		_ = services.AddScoped<IAuthorizationHandler, AdminAllowListHandler>();
		_ = services.AddHttpContextAccessor();
		_ = services.AddScoped<AccountCurrentUser>();
		_ = services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<AccountCurrentUser>());
		_ = services.AddScoped<ICurrentUserProvider>(provider => provider.GetRequiredService<AccountCurrentUser>());
		return services;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Binds the three settings sections and checks them when the host starts.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration.</param>
	private static void AddOptions(IServiceCollection services, IConfiguration configuration)
	{
		_ = services.AddOptions<GoogleAuthenticationOptions>().Bind(configuration.GetSection(GoogleAuthenticationOptions.SectionName)).ValidateOnStart();
		_ = services.AddOptions<TokenOptions>().Bind(configuration.GetSection(TokenOptions.SectionName)).ValidateOnStart();
		_ = services.AddOptions<AccountOptions>().Bind(configuration.GetSection(AccountOptions.SectionName)).ValidateOnStart();
		_ = services.AddOptions<AdminOptions>().Bind(configuration.GetSection(AdminOptions.SectionName));
		_ = services.AddSingleton<IValidateOptions<GoogleAuthenticationOptions>, GoogleAuthenticationOptionsValidator>();
		_ = services.AddSingleton<IValidateOptions<TokenOptions>, TokenOptionsValidator>();
		_ = services.AddSingleton<IValidateOptions<AccountOptions>, AccountOptionsValidator>();
	}

	/// <summary>
	/// Registers Pivot's challenge and ID token exchange for the clients of the phone and of the admin web app. The signing keys come from
	/// the container, so a test can put its own there while every other check stays real (ADR-0025).
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the client identifiers.</param>
	private static void AddGoogleSignIn(IServiceCollection services, IConfiguration configuration)
	{
		var google = configuration.GetSection(GoogleAuthenticationOptions.SectionName).Get<GoogleAuthenticationOptions>() ?? new GoogleAuthenticationOptions();
		string[] clients = [.. google.Audiences.Concat(google.AdminAudiences).Where(client => !string.IsNullOrWhiteSpace(client))];
		_ = services.AddSingleton<IConfigurationManager<OpenIdConnectConfiguration>>(CreateGoogleConfigurationManager);
		_ = services.AddPivotGoogleMobileSignIn(options =>
		{
			options.ServerClientIds = clients.Length == 0 ? [UnconfiguredClient] : clients;
			options.ChallengeLifetime = ChallengeLifetime;
			options.SigningKeySource = provider => provider.GetRequiredService<IConfigurationManager<OpenIdConnectConfiguration>>();
		});
		_ = services.AddScoped<IGoogleSignInChallengeStore, GoogleSignInChallengeStore>();
		_ = services.AddScoped<IGoogleSignInVerifier, PivotGoogleSignInVerifier>();
	}

	/// <summary>
	/// Creates the manager that reads and caches the metadata document of Google with its signing keys.
	/// </summary>
	/// <param name="provider">The service provider.</param>
	/// <returns>The manager.</returns>
	private static ConfigurationManager<OpenIdConnectConfiguration> CreateGoogleConfigurationManager(IServiceProvider provider)
	{
		var address = provider.GetRequiredService<IOptions<GoogleAuthenticationOptions>>().Value.MetadataAddress;
		var retriever = new HttpDocumentRetriever(provider.GetRequiredService<IHttpClientFactory>().CreateClient())
		{
			RequireHttps = address.StartsWith(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase),
		};
		return new ConfigurationManager<OpenIdConnectConfiguration>(address, new OpenIdConnectConfigurationRetriever(), retriever);
	}
	#endregion
}
