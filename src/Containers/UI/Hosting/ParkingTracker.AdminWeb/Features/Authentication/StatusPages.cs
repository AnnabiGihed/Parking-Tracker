using System.Globalization;
using System.Net;
using ParkingTracker.AdminWeb.Resources;

namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The two small pages the app answers outside the interactive shell, because after a refusal or a sign-out no circuit can
///              start: the 403 page of an account that may not use the app, and the page after signing out. Both are plain HTML with no
///              script, so they work under the strict content security policy and say nothing about why an account was refused.
/// </summary>
public static class StatusPages
{
	#region Constants
	/// <summary>
	/// The path of the page shown after signing out.
	/// </summary>
	public const string SignedOutPath = "/signed-out";

	/// <summary>
	/// The path of the page shown to an account that may not use the app.
	/// </summary>
	public const string ForbiddenPath = "/forbidden";
	#endregion

	#region Public Methods
	/// <summary>
	/// Writes the 403 page.
	/// </summary>
	/// <param name="response">The response to write.</param>
	/// <returns>A task that completes when the page is written.</returns>
	public static Task WriteForbiddenAsync(HttpResponse response)
	{
		ArgumentNullException.ThrowIfNull(response);
		response.StatusCode = StatusCodes.Status403Forbidden;
		return WritePageAsync(response, StatusPageTexts.AccessDeniedTitle, StatusPageTexts.AccessDeniedMessage);
	}

	/// <summary>
	/// Writes the page shown after signing out.
	/// </summary>
	/// <param name="response">The response to write.</param>
	/// <returns>A task that completes when the page is written.</returns>
	public static Task WriteSignedOutAsync(HttpResponse response)
	{
		ArgumentNullException.ThrowIfNull(response);
		return WritePageAsync(response, StatusPageTexts.SignedOutTitle, StatusPageTexts.SignedOutMessage);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes a page with a title, a sentence and a link to the start.
	/// </summary>
	/// <param name="response">The response to write.</param>
	/// <param name="title">The title.</param>
	/// <param name="message">The sentence.</param>
	/// <returns>A task that completes when the page is written.</returns>
	private static Task WritePageAsync(HttpResponse response, string title, string message)
	{
		response.ContentType = "text/html; charset=utf-8";
		var page = $"<!DOCTYPE html><html lang=\"{CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}\"><head><meta charset=\"utf-8\"><title>{WebUtility.HtmlEncode(title)}</title></head>" // not-user-text: the markup of the page, its texts come from StatusPageTexts
			+ $"<body><main><h1>{WebUtility.HtmlEncode(title)}</h1><p>{WebUtility.HtmlEncode(message)}</p><p><a href=\"/\">{WebUtility.HtmlEncode(StatusPageTexts.SignIn)}</a></p></main></body></html>"; // not-user-text: the markup of the page, its texts come from StatusPageTexts
		return response.WriteAsync(page);
	}
	#endregion
}
