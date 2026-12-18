using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace ParkingTracker.AdminWeb.Features.Authentication.Oidc;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Configures the OpenID Connect handler for Google: the authorization code flow with PKCE as a confidential client, the
///              scopes <c>openid</c> and <c>email</c>, no tokens saved in the cookie, no call to the user-info endpoint, claim names
///              left as Google sends them, and the handler's nonce check off because the API owns the nonce (see
///              <see cref="AdminOidcEvents"/>). The client ID and secret come from <see cref="GoogleOidcOptions"/>, read when the handler
///              is first used, so a start-up check can name a missing one before.
/// </summary>
public sealed class OpenIdConnectConfigurator : IConfigureNamedOptions<OpenIdConnectOptions>
{
	#region Constants
	/// <summary>
	/// The name of the OpenID Connect scheme.
	/// </summary>
	public const string SchemeName = "Google";

	/// <summary>
	/// The path that the remote sign-out of the handler listens on. No application serves it: the stock <c>/signout-oidc</c> would
	/// let any other site clear the session cookie with a plain GET without ending the server-side session, so the handler is given
	/// a path that is never requested and the only sign-out is the <c>POST /signout</c> with its antiforgery token.
	/// </summary>
	public const string DisabledRemoteSignOutPath = "/oidc-remote-signout-is-not-served";
	#endregion

	#region Fields
	/// <summary>
	/// The Google settings.
	/// </summary>
	private readonly GoogleOidcOptions google;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OpenIdConnectConfigurator"/> class.
	/// </summary>
	/// <param name="google">The Google settings.</param>
	public OpenIdConnectConfigurator(IOptions<GoogleOidcOptions> google)
	{
		ArgumentNullException.ThrowIfNull(google);
		this.google = google.Value;
	}
	#endregion

	#region IConfigureNamedOptions Implementation
	/// <inheritdoc />
	public void Configure(string? name, OpenIdConnectOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		if (!string.Equals(name, SchemeName, StringComparison.Ordinal))
		{
			return;
		}

		options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
		options.Authority = GoogleOidcOptions.Authority;
		options.ClientId = google.ClientId;
		options.ClientSecret = google.ClientSecret;
		options.ResponseType = OpenIdConnectResponseType.Code;
		options.UsePkce = true;
		options.RemoteSignOutPath = DisabledRemoteSignOutPath;
		options.SaveTokens = false;
		options.GetClaimsFromUserInfoEndpoint = false;
		options.MapInboundClaims = false;
		options.Scope.Clear();
		options.Scope.Add("openid");
		options.Scope.Add("email");
		options.EventsType = typeof(AdminOidcEvents);

		// The handler checks the state itself (its own correlation cookie and the protected state), as in the stock options.
		options.ProtocolValidator = new ApiNonceProtocolValidator { RequireNonce = false, RequireState = false, RequireStateValidation = false };
		options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
		options.NonceCookie.SecurePolicy = CookieSecurePolicy.Always;
	}

	/// <inheritdoc />
	public void Configure(OpenIdConnectOptions options) => Configure(SchemeName, options);
	#endregion
}
