using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Infrastructure.Upstream.Features.Documents;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The HTTP calls of the City documents, which depend on the phone Application types: the headers of a document and its
///              download with a fingerprint. They run with the same limit of time and failures as the shared <see cref="SourceHttp"/>.
/// </summary>
internal static class DocumentHttp
{
	#region Internal Methods
	/// <summary>
	/// Asks for the headers of a document. Any HTTP status is a result: the check of the document decides what it means.
	/// </summary>
	/// <param name="client">The client of the service.</param>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The status and the two headers, or a <c>Timeout</c> or <c>Unavailable</c> failure.</returns>
	internal static Task<Result<DocumentHeaders>> HeadAsync(HttpClient client, SourceCall call, string address, CancellationToken cancellationToken)
	{
		return SourceHttp.RunAsync(call, async token =>
		{
			using var request = new HttpRequestMessage(HttpMethod.Head, address);
			using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
			return Result.Success(new DocumentHeaders((int)response.StatusCode, HeaderText(response, "ETag"), HeaderText(response, "Last-Modified")));
		}, cancellationToken);
	}

	/// <summary>
	/// Downloads a document and fingerprints it while it is read, without keeping the bytes.
	/// </summary>
	/// <param name="client">The client of the service.</param>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>Whether the content is a PDF and its SHA-256, or a <c>Timeout</c> or <c>Unavailable</c> failure.</returns>
	internal static Task<Result<DownloadedDocument>> DownloadAsync(HttpClient client, SourceCall call, string address, CancellationToken cancellationToken)
	{
		return SourceHttp.RunAsync(call, async token =>
		{
			using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				return Result.Failure<DownloadedDocument>(SourceFailures.HttpStatus(call.Source, call.What, (int)response.StatusCode));
			}

			var body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
			await using var bodyDisposal = body.ConfigureAwait(false);
			var content = await DocumentFingerprint.ReadAsync(body, token).ConfigureAwait(false);
			return Result.Success(new DownloadedDocument(content.IsPdf, content.Sha256));
		}, cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads one header of a response as text.
	/// </summary>
	/// <param name="response">The HTTP response.</param>
	/// <param name="name">Name of the HTTP header, for example ETag.</param>
	/// <returns>The header value, or <see langword="null"/> when the header is absent.</returns>
	private static string? HeaderText(HttpResponseMessage response, string name)
	{
		if (response.Headers.NonValidated.TryGetValues(name, out var values) || response.Content.Headers.NonValidated.TryGetValues(name, out values))
		{
			return values.ToString();
		}

		return null;
	}
	#endregion
}
