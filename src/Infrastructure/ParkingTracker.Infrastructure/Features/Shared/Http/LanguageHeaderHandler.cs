using System.Globalization;

namespace ParkingTracker.Infrastructure.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Adds <c>Accept-Language</c> with the language the app shows to every request to the API (ADR-0044), so that the error
///              texts of the server come in that language. The language is the UI culture of the thread that sends, which the app sets
///              for the whole process when the language is applied. A request that already carries the header keeps it.
/// </summary>
internal sealed class LanguageHeaderHandler : DelegatingHandler
{
	#region Overrides
	/// <inheritdoc />
	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (request.Headers.AcceptLanguage.Count == 0)
		{
			request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
		}

		return base.SendAsync(request, cancellationToken);
	}
	#endregion
}
