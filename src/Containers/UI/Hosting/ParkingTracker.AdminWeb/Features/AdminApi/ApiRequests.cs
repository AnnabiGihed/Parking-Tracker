using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ParkingTracker.AdminWeb.Features.Localization;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the requests of the admin app to the API: the bearer token when there is one, and X-Forwarded-For set to the
///              visitor's address so that the API's per-address limits (sign-in and refresh) count per visitor and not once for the
///              whole admin app. The proxy key is a default header of the HTTP client, set where the client is registered, because
///              it never changes. The request carries the language of the page in Accept-Language, so that the sentences of the API
///              (a refused schedule, for example) come back in it. A request is built anew for each send, since a message cannot be sent twice.
/// </summary>
public static class ApiRequests
{
	#region Constants
	/// <summary>
	/// The header that carries the client address the API should count.
	/// </summary>
	public const string ForwardedForHeader = "X-Forwarded-For"; // not-user-text: an HTTP header name

	/// <summary>
	/// The route prefix of version 1 of the API.
	/// </summary>
	public const string Prefix = "api/v1/";
	#endregion

	#region Static Instances
	/// <summary>
	/// The JSON settings of the API: camel case names and enums as text.
	/// </summary>
	public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds a request for the API.
	/// </summary>
	/// <param name="method">The HTTP method.</param>
	/// <param name="route">The route after <see cref="Prefix"/>, with its query.</param>
	/// <param name="visitorAddress">The address of the visitor, or <see langword="null"/> when unknown.</param>
	/// <param name="bearerToken">The access token, or <see langword="null"/> for an anonymous endpoint.</param>
	/// <param name="body">The JSON body, or <see langword="null"/> for none.</param>
	/// <returns>The request, which the caller disposes.</returns>
	public static HttpRequestMessage Create(HttpMethod method, string route, string? visitorAddress, string? bearerToken, object? body = null)
	{
		var request = new HttpRequestMessage(method, Prefix + route);
		if (!string.IsNullOrEmpty(visitorAddress))
		{
			request.Headers.TryAddWithoutValidation(ForwardedForHeader, visitorAddress);
		}

		var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
		if (AdminLanguages.IsSupported(language))
		{
			request.Headers.AcceptLanguage.ParseAdd(language);
		}

		if (!string.IsNullOrEmpty(bearerToken))
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
		}

		if (body is not null)
		{
			request.Content = JsonContent.Create(body, body.GetType(), options: Json);
		}

		return request;
	}
	#endregion
}
