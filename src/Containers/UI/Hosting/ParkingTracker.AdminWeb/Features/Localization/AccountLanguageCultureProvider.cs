using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using ParkingTracker.AdminWeb.Features.Authentication;

namespace ParkingTracker.AdminWeb.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The culture of a request from the language stored with the admin account (ADR-0044, section 6), which the sign-in keeps
///              in the authentication cookie as a claim. The request localization runs before authentication, so that the pages the
///              sign-in itself writes are localized too; for that reason this provider reads the cookie ticket itself, without the
///              validation events of the cookie handler (the language only chooses wording, and the handler validates the session
///              when the request reaches the app). A request without a cookie, a cookie that cannot be read or a ticket without a
///              supported language gives no answer, so the <c>Accept-Language</c> header and then English decide.
/// </summary>
public sealed class AccountLanguageCultureProvider : RequestCultureProvider
{
	#region Public Methods
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="httpContext"/> is <see langword="null"/>.</exception>
	public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
	{
		ArgumentNullException.ThrowIfNull(httpContext);
		var options = httpContext.RequestServices.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme);
		var cookie = options.CookieManager.GetRequestCookie(httpContext, AdminAuthenticationExtensions.CookieName);
		var language = string.IsNullOrEmpty(cookie) ? null : options.TicketDataFormat.Unprotect(cookie)?.Principal.FindFirst(AdminClaims.Language)?.Value;
		return Task.FromResult(AdminLanguages.IsSupported(language) ? new ProviderCultureResult(language) : null);
	}
	#endregion
}
