using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using ParkingTracker.AdminWeb.Features.Authentication;

namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The events of the admin cookie. On every request it asks the <see cref="IAdminSessionValidator"/> whether the subject is
///              still on the allow-list and the server-side session still exists; when not it revokes the session at the API (DELETE
///              sessions/current), drops the entry, rejects the principal and clears the cookie. An account that is signed in but
///              refused by a policy gets the plain 403 page, not a redirect to a login or access-denied path.
/// </summary>
public sealed class AdminCookieEvents : CookieAuthenticationEvents
{
	#region Fields
	/// <summary>
	/// Decides whether the principal may still use the app.
	/// </summary>
	private readonly IAdminSessionValidator validator;

	/// <summary>
	/// Ends a session on the server side.
	/// </summary>
	private readonly IAdminSessionService sessions;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminCookieEvents"/> class.
	/// </summary>
	/// <param name="validator">Decides whether the principal may still use the app.</param>
	/// <param name="sessions">Ends a session on the server side.</param>
	public AdminCookieEvents(IAdminSessionValidator validator, IAdminSessionService sessions)
	{
		this.validator = validator;
		this.sessions = sessions;
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		if (validator.IsValid(context.Principal))
		{
			return;
		}

		var sessionId = context.Principal?.FindFirst(AdminClaims.SessionId)?.Value;
		await sessions.EndAsync(sessionId, VisitorAddress.From(context.HttpContext), context.HttpContext.RequestAborted).ConfigureAwait(false);
		context.RejectPrincipal();
		await context.HttpContext.SignOutAsync(context.Scheme.Name).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
	{
		ArgumentNullException.ThrowIfNull(context);
		return StatusPages.WriteForbiddenAsync(context.Response);
	}
	#endregion
}
