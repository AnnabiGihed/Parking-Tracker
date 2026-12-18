using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;

namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The endpoints outside the interactive shell: <c>POST /signout</c> (antiforgery token required) revokes the session at
///              the API, drops the server-side entry and clears the cookie, then redirects to the signed-out page; the signed-out and
///              forbidden pages are anonymous. The sign-out does not end the Google session, which the owner keeps for other apps.
/// </summary>
public static class SignOutEndpoint
{
	#region Constants
	/// <summary>
	/// The path of the sign-out endpoint.
	/// </summary>
	public const string Path = "/signout";
	#endregion

	#region Public Methods
	/// <summary>
	/// Maps the sign-out endpoint and the two anonymous pages.
	/// </summary>
	/// <param name="endpoints">The endpoint route builder.</param>
	/// <returns>The same endpoint route builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is <see langword="null"/>.</exception>
	public static IEndpointRouteBuilder MapSignOut(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);
		_ = endpoints.MapPost(Path, SignOutAsync).RequireAuthorization();
		_ = endpoints.MapGet(StatusPages.SignedOutPath, context => StatusPages.WriteSignedOutAsync(context.Response)).AllowAnonymous();
		_ = endpoints.MapGet(StatusPages.ForbiddenPath, context => StatusPages.WriteForbiddenAsync(context.Response)).AllowAnonymous();
		return endpoints;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Signs the user out after checking the antiforgery token.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <param name="antiforgery">Checks the antiforgery token of the form.</param>
	/// <param name="sessions">Ends a session on the server side.</param>
	/// <returns>A redirect to the signed-out page, or 400 for a missing or wrong token.</returns>
	private static async Task<IResult> SignOutAsync(HttpContext context, IAntiforgery antiforgery, IAdminSessionService sessions)
	{
		try
		{
			await antiforgery.ValidateRequestAsync(context).ConfigureAwait(false);
		}
		catch (AntiforgeryValidationException)
		{
			return Results.BadRequest();
		}

		var sessionId = context.User.FindFirst(AdminClaims.SessionId)?.Value;
		await sessions.EndAsync(sessionId, VisitorAddress.From(context), context.RequestAborted).ConfigureAwait(false);
		await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
		return Results.Redirect(StatusPages.SignedOutPath);
	}
	#endregion
}
