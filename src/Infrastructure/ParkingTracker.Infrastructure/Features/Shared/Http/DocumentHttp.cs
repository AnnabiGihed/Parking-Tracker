using System.Security.Cryptography;
using ParkingTracker.Application.Features.Sectors.Abstractions;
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
	#region Constants
	/// <summary>
	/// The number of bytes that tell a PDF.
	/// </summary>
	private const int PdfSignatureLength = 4;

	/// <summary>
	/// The size of the read buffer, in bytes.
	/// </summary>
	private const int ReadBufferLength = 81920;
	#endregion

	#region Static Instances
	/// <summary>
	/// The first bytes of every PDF.
	/// </summary>
	private static readonly byte[] PdfSignature = "%PDF"u8.ToArray();
	#endregion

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
			return Result.Success(await FingerprintAsync(body, token).ConfigureAwait(false));
		}, cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the document stream once, to hash it and to check its first bytes.
	/// </summary>
	/// <param name="body">The response content stream, read once from start to end.</param>
	/// <param name="cancellationToken">Cancels the request when the time limit is reached.</param>
	/// <returns>The hash, the size and whether the bytes start like a PDF.</returns>
	private static async Task<DownloadedDocument> FingerprintAsync(Stream body, CancellationToken cancellationToken)
	{
		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		var signature = new byte[PdfSignatureLength];
		var buffer = new byte[ReadBufferLength];
		var length = 0;
		int read;
		while ((read = await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
		{
			if (length < PdfSignatureLength)
			{
				buffer.AsSpan(0, Math.Min(read, PdfSignatureLength - length)).CopyTo(signature.AsSpan(length));
			}

			hash.AppendData(buffer, 0, read);
			length += read;
		}

		var isPdf = length > PdfSignatureLength && signature.AsSpan().SequenceEqual(PdfSignature);
		return new DownloadedDocument(isPdf, Convert.ToHexStringLower(hash.GetHashAndReset()));
	}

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
