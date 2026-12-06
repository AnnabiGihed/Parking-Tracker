using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.AdminWeb.Features.Authentication;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Puts two test-only endpoints in front of the pipeline of the host under test: <c>/__test/signin</c> signs in with the real
///              cookie scheme (so the cookie events, the policy and the session check all run on later requests) and
///              <c>/__test/antiforgery</c> hands out the antiforgery field name and token the sign-out form needs. They exist only in
///              the test host.
/// </summary>
public sealed class TestEndpointsFilter : IStartupFilter
{
	#region Constants
	/// <summary>
	/// The path that signs in.
	/// </summary>
	public const string SignInPath = "/__test/signin";

	/// <summary>
	/// The path that hands out the antiforgery token.
	/// </summary>
	public const string AntiforgeryPath = "/__test/antiforgery";
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
	{
		ArgumentNullException.ThrowIfNull(next);
		return app =>
		{
			// UseWhen, not Map: Map moves the path into the path base, and the antiforgery cookie takes its path from the path base.
			app.UseWhen(context => context.Request.Path.Equals(SignInPath, StringComparison.Ordinal), branch => branch.Run(SignInAsync));
			app.UseWhen(context => context.Request.Path.Equals(AntiforgeryPath, StringComparison.Ordinal), branch => branch.Run(AntiforgeryAsync));
			next(app);
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Signs in with the subject and session id of the query.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <returns>A task that completes when the cookie is set.</returns>
	private static async Task SignInAsync(HttpContext context)
	{
		var identity = new ClaimsIdentity("Test", AdminClaims.Email, "role");
		identity.AddClaim(new Claim(AdminClaims.Subject, context.Request.Query["sub"].ToString()));
		identity.AddClaim(new Claim(AdminClaims.Email, "admin@example.test"));
		identity.AddClaim(new Claim(AdminClaims.SessionId, context.Request.Query["sid"].ToString()));
		await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity)).ConfigureAwait(false);
		context.Response.StatusCode = StatusCodes.Status204NoContent;
	}

	/// <summary>
	/// Writes the antiforgery field name and token as two lines.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <returns>A task that completes when the answer is written.</returns>
	private static async Task AntiforgeryAsync(HttpContext context)
	{
		var authenticated = await context.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
		context.User = authenticated.Principal ?? context.User;
		var tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
		await context.Response.WriteAsync($"{tokens.FormFieldName}\n{tokens.RequestToken}", context.RequestAborted).ConfigureAwait(false);
	}
	#endregion
}
