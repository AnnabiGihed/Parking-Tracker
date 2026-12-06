using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ParkingTracker.AdminWeb.Features.AdminApi;

namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The events of the Google sign-in, which carry the design of the admin sign-in.
///              Before the redirect to Google it asks the API for a single-use nonce (POST sessions/challenges) and sends that nonce to
///              Google; it does so only when a sign-in really starts. The handler's own nonce check is off, because the API checks the
///              nonce when it receives the ID token, and its store is server-side and single use; state and PKCE still protect the flow.
///              After Google answered it requires a verified e-mail address and a subject on the allow-list, exchanges the ID token at
///              the API (POST sessions), keeps the API tokens in the session store and puts only the session id in the cookie.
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
	/// <param name="store">The sessions.</param>
	/// <param name="allowList">The allow-list.</param>
	/// <param name="logger">The log.</param>
	public AdminOidcEvents(ISessionApi api, IAdminSessionStore store, IAdminAllowList allowList, ILogger<AdminOidcEvents> logger)
	{
		this.api = api;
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
			await RefuseAsync(context, "the account is not an admin or its e-mail address is not verified").ConfigureAwait(false);
			return;
		}

		var tokens = await api.ExchangeAsync(idToken, VisitorAddress.From(context.HttpContext), context.HttpContext.RequestAborted).ConfigureAwait(false);
		if (tokens.IsFailure)
		{
			await RefuseAsync(context, $"the API refused the ID token ({tokens.Error.Code})").ConfigureAwait(false);
			return;
		}

		context.Principal = CookiePrincipal(principal, store.Create(tokens.Value));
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
	/// Builds the principal of the cookie: the subject, the e-mail address and the session id, nothing else.
	/// </summary>
	/// <param name="idTokenPrincipal">The principal read from the ID token.</param>
	/// <param name="sessionId">The id of the new session.</param>
	/// <returns>The principal to sign in with the cookie scheme.</returns>
	private static ClaimsPrincipal CookiePrincipal(ClaimsPrincipal idTokenPrincipal, string sessionId)
	{
		var identity = new ClaimsIdentity("Google", AdminClaims.Email, "role");
		identity.AddClaim(new Claim(AdminClaims.Subject, idTokenPrincipal.FindFirst(AdminClaims.Subject)!.Value));
		identity.AddClaim(new Claim(AdminClaims.Email, idTokenPrincipal.FindFirst(AdminClaims.Email)?.Value ?? string.Empty));
		identity.AddClaim(new Claim(AdminClaims.SessionId, sessionId));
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
