using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ParkingTracker.AdminWeb.Features.Authentication.AllowList;
using ParkingTracker.AdminWeb.Features.Authentication.Oidc;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;
using ParkingTracker.AdminWeb.Features.Authentication.Tokens;
using ParkingTracker.AdminWeb.Features.Hosting;
using Pivot.Framework.Authentication.Google.Browser;

namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Registers the sign-in of the admin app (architecture 3.10): the settings and their start-up check, the allow-list, the
///              server-side session store and the token broker, the cookie scheme (<c>__Host-</c> name, Secure, HttpOnly, SameSite=Lax,
///              one sliding hour), the OpenID Connect scheme for Google, both on Pivot's Google sign-in for browsers (ADR-0050), the policy <c>AdminOnly</c> that is also the fallback policy
///              (so every endpoint, the Blazor hub and the dashboard need it unless an endpoint says it is anonymous), and the
///              authentication state of the circuits with its revalidation.
/// </summary>
public static class AdminAuthenticationExtensions
{
	#region Constants
	/// <summary>
	/// The name of the policy that admits only the accounts of the allow-list.
	/// </summary>
	public const string AdminPolicyName = "AdminOnly";

	/// <summary>
	/// The name of the cookie; the <c>__Host-</c> prefix makes the browser accept it only as Secure, without a Domain and for the whole site.
	/// </summary>
	public const string CookieName = "__Host-pt-admin";

	/// <summary>
	/// The name of the OpenID Connect scheme.
	/// </summary>
	public const string GoogleSchemeName = "Google";

	/// <summary>
	/// What a Development run without the Google client settings gets, because Pivot refuses blank ones when it registers the sign-in:
	/// the site starts and Google refuses the sign-in. Outside Development <see cref="GoogleOidcOptionsValidator"/> stops the host first.
	/// </summary>
	private const string UnconfiguredClient = "google-client-not-configured";
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the sign-in and the authorization of the admin app.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configuration">The configuration with the <c>Admin</c> and <c>Authentication:Google</c> sections.</param>
	/// <returns>The same service collection.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddAdminAuthentication(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);
		_ = services.AddOptions<AdminOptions>().Bind(configuration.GetSection(AdminOptions.SectionName));
		_ = services.AddOptions<GoogleOidcOptions>().Bind(configuration.GetSection(GoogleOidcOptions.SectionName)).ValidateOnStart();
		_ = services.AddSingleton<IValidateOptions<GoogleOidcOptions>, GoogleOidcOptionsValidator>();
		services.TryAddSingleton(TimeProvider.System);
		_ = services.AddHttpContextAccessor();
		AddSessionServices(services);
		var google = configuration.GetSection(GoogleOidcOptions.SectionName).Get<GoogleOidcOptions>() ?? new GoogleOidcOptions();
		_ = services.AddAuthentication(options =>
			{
				options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
				options.DefaultChallengeScheme = GoogleSchemeName;
			})
			.AddPivotGoogleBrowser(options =>
			{
				options.ClientId = ValueOrUnconfigured(google.ClientId);
				options.ClientSecret = ValueOrUnconfigured(google.ClientSecret);
				options.CallbackPath = SignInRateLimitMiddleware.CallbackPath;
				options.OidcScheme = GoogleSchemeName;
				options.CookieScheme = CookieAuthenticationDefaults.AuthenticationScheme;
				options.ConfigureCookie = ConfigureCookie;
				options.ConfigureOpenIdConnect = ConfigureOpenIdConnect;
			});
		AddAuthorization(services);
		return services;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Registers the allow-list, the session store, the broker, the validator and the events.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddSessionServices(IServiceCollection services)
	{
		_ = services.AddSingleton<IAdminAllowList, AdminAllowList>();
		_ = services.AddSingleton<IAdminSessionStore, AdminSessionStore>();
		_ = services.AddSingleton<IAdminTokenBroker, AdminTokenBroker>();
		_ = services.AddSingleton<IAdminSessionService, AdminSessionService>();
		_ = services.AddSingleton<IAdminSessionValidator, AdminSessionValidator>();
		_ = services.AddScoped<VisitorAddress>();
		_ = services.AddTransient<AdminCookieEvents>();
		_ = services.AddTransient<AdminOidcEvents>();
	}

	/// <summary>
	/// Sets the name, the path and the lifetime of the cookie; Pivot sets Secure, HttpOnly and SameSite=Lax. The 8 hours of absolute lifetime are kept by the session store, not by the cookie,
	/// because the sliding renewal of the cookie moves its own issue time.
	/// </summary>
	/// <param name="options">The cookie options.</param>
	private static void ConfigureCookie(CookieAuthenticationOptions options)
	{
		options.Cookie.Name = CookieName;
		options.Cookie.Path = "/";
		options.ExpireTimeSpan = TimeSpan.FromHours(1);
		options.SlidingExpiration = true;
		options.EventsType = typeof(AdminCookieEvents);
	}

	/// <summary>
	/// Adds what is particular to this app to Pivot's code flow with PKCE: the events that take the nonce from the API and exchange the
	/// ID token there, and no nonce check in the handler, because the API owns the nonce (see <see cref="ApiNonceProtocolValidator"/>).
	/// </summary>
	/// <param name="options">The OpenID Connect options.</param>
	private static void ConfigureOpenIdConnect(OpenIdConnectOptions options)
	{
		options.EventsType = typeof(AdminOidcEvents);

		// The handler checks the state itself (its own correlation cookie and the protected state), as in the stock options.
		options.ProtocolValidator = new ApiNonceProtocolValidator { RequireNonce = false, RequireState = false, RequireStateValidation = false };
	}

	/// <summary>
	/// Replaces a missing client setting, so that the sign-in can be registered before the options are validated.
	/// </summary>
	/// <param name="value">The configured value.</param>
	/// <returns>The value, or <see cref="UnconfiguredClient"/>.</returns>
	private static string ValueOrUnconfigured(string? value) => string.IsNullOrWhiteSpace(value) ? UnconfiguredClient : value;

	/// <summary>
	/// Registers the policy <c>AdminOnly</c> as a named and as the fallback policy, and the state provider of the circuits.
	/// </summary>
	/// <param name="services">The service collection.</param>
	private static void AddAuthorization(IServiceCollection services)
	{
		_ = services.AddSingleton<IAuthorizationHandler, AdminSubjectHandler>();
		_ = services.AddAuthorization(options =>
		{
			var admin = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new AdminSubjectRequirement()).Build();
			options.AddPolicy(AdminPolicyName, admin);
			options.FallbackPolicy = admin;
		});
		_ = services.AddCascadingAuthenticationState();
		_ = services.AddScoped<AuthenticationStateProvider, AdminAuthenticationStateProvider>();
	}
	#endregion
}
