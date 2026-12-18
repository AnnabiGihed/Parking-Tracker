using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Authentication.AllowList;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;
using ParkingTracker.AdminWeb.Features.Localization;

namespace ParkingTracker.AdminWeb.Features.Authentication.Oidc;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The events of the Google sign-in, which carry the design of the admin sign-in.
///              Before the redirect to Google it asks the API for a single-use nonce (POST sessions/challenges) and sends that nonce to
///              Google; it does so only when a sign-in really starts. The handler's own nonce check is off, because the API checks the
///              nonce when it receives the ID token, and its store is server-side and single use; state and PKCE still protect the flow.
///              After Google answered it requires a verified e-mail address and a subject on the allow-list, exchanges the ID token at
///              the API (POST sessions), keeps the API tokens in the session store and puts the session id, with the language stored with the account (read
///              at the API; a failed read does not stop the sign-in), in the cookie.
///              Any refusal answers 403 with the plain page, whatever the cause, and keeps the cause in the log.
/// </summary>
public sealed partial class AdminOidcEvents : OpenIdConnectEvents
{
	#region Fields
	/// <summary>
	/// The session endpoints of the API.
	/// </summary>
	private readonly ISessionApi api;

	/// <summary>
	/// The preferences endpoint of the API, which holds the language of the account.
	/// </summary>
	private readonly IPreferencesApi preferences;

	/// <summary>
	/// The sessions.
	/// </summary>
	private readonly IAdminSessionStore store;

	/// <summary>
	/// The allow-list.
	/// </summary>
	private readonly IAdminAllowList allowList;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AdminOidcEvents> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminOidcEvents"/> class.
	/// </summary>
	/// <param name="api">The session endpoints of the API.</param>
	/// <param name="preferences">The preferences endpoint of the API.</param>
	/// <param name="store">The sessions.</param>
	/// <param name="allowList">The allow-list.</param>
	/// <param name="logger">The log.</param>
	public AdminOidcEvents(ISessionApi api, IPreferencesApi preferences, IAdminSessionStore store, IAdminAllowList allowList, ILogger<AdminOidcEvents> logger)
	{
		this.api = api;
		this.preferences = preferences;
		this.store = store;
		this.allowList = allowList;
		this.logger = logger;
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override async Task RedirectToIdentityProvider(RedirectContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		if (context.ProtocolMessage.RequestType != OpenIdConnectRequestType.Authentication)
		{
			return;
		}

		var challenge = await api.CreateChallengeAsync(VisitorAddress.From(context.HttpContext), context.HttpContext.RequestAborted).ConfigureAwait(false);
		if (challenge.IsFailure)
		{
			LogNoChallenge(challenge.Error.Code);
			context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
			context.HandleResponse();
			return;
		}

		context.ProtocolMessage.Nonce = challenge.Value.Nonce;
	}

	/// <inheritdoc />
	public override async Task TokenValidated(TokenValidatedContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		var principal = context.Principal;
		var idToken = context.TokenEndpointResponse?.IdToken ?? context.ProtocolMessage.IdToken;
		if (principal is null || string.IsNullOrEmpty(idToken) || !MayUseTheApp(principal))
		{
			await RefuseAsync(context, "the account is not an admin or its e-mail address is not verified").ConfigureAwait(false); // not-user-text: a reason written to the log, never shown
			return;
		}

		var tokens = await api.ExchangeAsync(idToken, VisitorAddress.From(context.HttpContext), context.HttpContext.RequestAborted).ConfigureAwait(false);
		if (tokens.IsFailure)
		{
			await RefuseAsync(context, $"the API refused the ID token ({tokens.Error.Code})").ConfigureAwait(false); // not-user-text: a reason written to the log, never shown
			return;
		}

		var language = await StoredLanguageAsync(tokens.Value.AccessToken, context.HttpContext).ConfigureAwait(false);
		context.Principal = CookiePrincipal(principal, store.Create(tokens.Value), language);
	}

	/// <inheritdoc />
	public override Task RemoteFailure(RemoteFailureContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		LogRemoteFailure(context.Failure?.GetType().Name);
		context.HandleResponse();
		return StatusPages.WriteForbiddenAsync(context.Response);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Logs that the API gave no sign-in challenge.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	[LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The API gave no sign-in challenge: {Code}")]
	private partial void LogNoChallenge(string code);

	/// <summary>
	/// Logs that a sign-in was refused.
	/// </summary>
	/// <param name="reason">The reason.</param>
	[LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "A Google sign-in was refused: {Reason}")]
	private partial void LogRefused(string reason);

	/// <summary>
	/// Logs that Google or the callback failed.
	/// </summary>
	/// <param name="failure">The type of the failure.</param>
	[LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The Google sign-in failed: {Failure}")]
	private partial void LogRemoteFailure(string? failure);

	/// <summary>
	/// Tells whether the ID token names a verified e-mail address and a subject on the allow-list.
	/// </summary>
	/// <param name="principal">The principal read from the ID token.</param>
	/// <returns><see langword="true"/> when both hold.</returns>
	private bool MayUseTheApp(ClaimsPrincipal principal)
	{
		var verified = string.Equals(principal.FindFirst(AdminClaims.EmailVerified)?.Value, "true", StringComparison.OrdinalIgnoreCase);
		return verified && allowList.Contains(principal.FindFirst(AdminClaims.Subject)?.Value);
	}

	/// <summary>
	/// Reads the language stored with the account. A failure of the read, or a language the app does not offer, gives no language, so
	/// the sign-in goes on and the browser's language decides.
	/// </summary>
	/// <param name="accessToken">The access token of the new session.</param>
	/// <param name="httpContext">The HTTP context of the sign-in callback.</param>
	/// <returns>The language code, or <see langword="null"/>.</returns>
	private async Task<string?> StoredLanguageAsync(string accessToken, HttpContext httpContext)
	{
		var stored = await preferences.GetAsync(accessToken, VisitorAddress.From(httpContext), httpContext.RequestAborted).ConfigureAwait(false);
		return stored.IsSuccess && AdminLanguages.IsSupported(stored.Value.Language) ? stored.Value.Language : null;
	}

	/// <summary>
	/// Builds the principal of the cookie: the subject, the e-mail address, the session id and the stored language, nothing else.
	/// </summary>
	/// <param name="idTokenPrincipal">The principal read from the ID token.</param>
	/// <param name="sessionId">The id of the new session.</param>
	/// <param name="language">The language stored with the account, or <see langword="null"/>.</param>
	/// <returns>The principal to sign in with the cookie scheme.</returns>
	private static ClaimsPrincipal CookiePrincipal(ClaimsPrincipal idTokenPrincipal, string sessionId, string? language)
	{
		var identity = new ClaimsIdentity("Google", AdminClaims.Email, "role");
		identity.AddClaim(new Claim(AdminClaims.Subject, idTokenPrincipal.FindFirst(AdminClaims.Subject)!.Value));
		identity.AddClaim(new Claim(AdminClaims.Email, idTokenPrincipal.FindFirst(AdminClaims.Email)?.Value ?? string.Empty));
		identity.AddClaim(new Claim(AdminClaims.SessionId, sessionId));
		if (language is not null)
		{
			identity.AddClaim(new Claim(AdminClaims.Language, language));
		}

		return new ClaimsPrincipal(identity);
	}

	/// <summary>
	/// Ends the sign-in with the 403 page and logs why.
	/// </summary>
	/// <param name="context">The context of the validated token.</param>
	/// <param name="reason">The reason, for the log only.</param>
	/// <returns>A task that completes when the page is written.</returns>
	private async Task RefuseAsync(TokenValidatedContext context, string reason)
	{
		LogRefused(reason);
		context.HandleResponse();
		await StatusPages.WriteForbiddenAsync(context.Response).ConfigureAwait(false);
	}
	#endregion
}
