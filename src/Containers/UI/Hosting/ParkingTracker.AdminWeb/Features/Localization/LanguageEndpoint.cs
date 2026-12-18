using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Authentication.Tokens;

namespace ParkingTracker.AdminWeb.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The endpoint behind the language menu of the shell (ADR-0044, section 6): <c>POST /language</c> (antiforgery token
///              required) stores the chosen language with the account at the API, writes it into the authentication cookie as the
///              <see cref="AdminClaims.Language"/> claim (a circuit cannot set a cookie, so this is a plain form post, like the sign-out)
///              and redirects back to the page the admin was on, which then loads in the new language. When the API does not accept the
///              language, the cookie stays as it was and the admin returns to the same page, in the same language.
/// </summary>
public static partial class LanguageEndpoint
{
	#region Constants
	/// <summary>
	/// The path of the endpoint.
	/// </summary>
	public const string Path = "/language";

	/// <summary>
	/// The name of the form field that holds the language code.
	/// </summary>
	public const string LanguageField = "language";

	/// <summary>
	/// The name of the form field that holds the page to return to.
	/// </summary>
	public const string ReturnField = "returnUrl";

	/// <summary>
	/// The category of the logger of the endpoint.
	/// </summary>
	private const string LoggerCategory = "ParkingTracker.AdminWeb.Features.Localization.LanguageEndpoint";

	/// <summary>
	/// The address used when the requested one is not a path of this site.
	/// </summary>
	private const string HomePath = "/";
	#endregion

	#region Public Methods
	/// <summary>
	/// Maps the endpoint.
	/// </summary>
	/// <param name="endpoints">The endpoint route builder.</param>
	/// <returns>The same endpoint route builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is <see langword="null"/>.</exception>
	public static IEndpointRouteBuilder MapLanguage(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);
		_ = endpoints.MapPost(Path, ChangeAsync).RequireAuthorization();
		return endpoints;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Changes the language after checking the antiforgery token and the code.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <param name="antiforgery">Checks the antiforgery token of the form.</param>
	/// <param name="tokens">Gives the access token of the session.</param>
	/// <param name="preferences">The preferences endpoint of the API.</param>
	/// <param name="loggers">Creates the logger of the endpoint.</param>
	/// <returns>A redirect back to the page, or 400 for a missing token or a language that is not offered.</returns>
	private static async Task<IResult> ChangeAsync(HttpContext context, IAntiforgery antiforgery, IAdminTokenBroker tokens, IPreferencesApi preferences, ILoggerFactory loggers)
	{
		var logger = loggers.CreateLogger(LoggerCategory);
		try
		{
			await antiforgery.ValidateRequestAsync(context).ConfigureAwait(false);
		}
		catch (AntiforgeryValidationException)
		{
			return Results.BadRequest();
		}

		var form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
		var language = form[LanguageField].ToString();
		var target = LocalTarget(form[ReturnField].ToString());
		if (!AdminLanguages.IsSupported(language))
		{
			return Results.BadRequest();
		}

		var sessionId = context.User.FindFirst(AdminClaims.SessionId)?.Value;
		var visitor = VisitorAddress.From(context);
		var token = string.IsNullOrEmpty(sessionId) ? null : await tokens.GetAccessTokenAsync(sessionId, visitor, context.RequestAborted).ConfigureAwait(false);
		if (token is null || token.IsFailure)
		{
			LogTokenUnavailable(logger);
			return Results.Redirect(target);
		}

		var saved = await preferences.SaveLanguageAsync(token.Value, language, visitor, context.RequestAborted).ConfigureAwait(false);
		if (saved.IsSuccess)
		{
			await WriteClaimAsync(context, language).ConfigureAwait(false);
		}
		else
		{
			LogSaveFailed(logger);
		}

		return Results.Redirect(target);
	}

	/// <summary>
	/// Signs the cookie in again with the new language claim, keeping its other claims and its properties.
	/// </summary>
	/// <param name="context">The HTTP context.</param>
	/// <param name="language">The language code.</param>
	/// <returns>A task that completes when the cookie is written.</returns>
	private static async Task WriteClaimAsync(HttpContext context, string language)
	{
		var current = await context.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
		if (current.Principal?.Identity is not ClaimsIdentity source)
		{
			return;
		}

		var identity = new ClaimsIdentity(source.Claims.Where(claim => !string.Equals(claim.Type, AdminClaims.Language, StringComparison.Ordinal)), source.AuthenticationType, AdminClaims.Email, "role");
		identity.AddClaim(new Claim(AdminClaims.Language, language));
		await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), current.Properties).ConfigureAwait(false);
	}

	/// <summary>
	/// Keeps a return address only when it is a path of this site, so the endpoint cannot be used to send the admin elsewhere.
	/// A control, whitespace or backslash character is refused because browsers strip or turn it into a slash, which can turn
	/// <c>/&lt;tab&gt;/host</c> or <c>/\host</c> into <c>//host</c>.
	/// </summary>
	/// <param name="requested">The address from the form.</param>
	/// <returns>The address, or <c>/</c>.</returns>
	private static string LocalTarget(string requested)
	{
		if (string.IsNullOrEmpty(requested) || requested[0] != '/' || requested.StartsWith("//", StringComparison.Ordinal))
		{
			return HomePath;
		}

		var hasForbiddenCharacter = requested.Any(character => char.IsControl(character) || char.IsWhiteSpace(character) || character == '\\');
		return hasForbiddenCharacter || !Uri.TryCreate(requested, UriKind.Relative, out _) ? HomePath : requested;
	}

	/// <summary>
	/// Logs that the access token of the session was not available, so the language was not saved.
	/// </summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The language was not changed: no access token for the session.")]
	private static partial void LogTokenUnavailable(ILogger logger);

	/// <summary>
	/// Logs that the API did not save the language.
	/// </summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The language was not changed: the API did not save it.")]
	private static partial void LogSaveFailed(ILogger logger);
	#endregion
}
