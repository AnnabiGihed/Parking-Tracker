using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Contracts.Features.CityDocuments;
using ParkingTracker.Infrastructure.Upstream.Features.Documents;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

namespace ParkingTracker.Infrastructure.Features.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Delivers the City documents over HTTP (ADR-0053). Each document is fetched from <c>https://www.bruxelles.be</c> only,
///              by a client that carries no sign-in and follows no redirect, held in memory, checked to be a PDF and sent to our server
///              by the client that carries the sign-in. The moment of the next attempt after a failure is kept in memory only.
/// </summary>
internal sealed partial class CityDocumentsCourier : ICityDocumentsCourier, IDisposable
{
	#region Constants
	/// <summary>
	/// The name of the HTTP client that reads the City's website.
	/// </summary>
	public const string CityClientName = "CityDocumentsCourier.City";

	/// <summary>
	/// The name of the HTTP client that sends to our server.
	/// </summary>
	public const string ServerClientName = "CityDocumentsCourier.Server";

	/// <summary>
	/// The only host a document is fetched from.
	/// </summary>
	private const string CityHost = "www.bruxelles.be";
	#endregion

	#region Static Instances
	/// <summary>
	/// How long the courier waits after a failed attempt.
	/// </summary>
	private static readonly TimeSpan PauseAfterFailure = TimeSpan.FromHours(24);
	#endregion

	#region Fields
	/// <summary>
	/// Creates the two HTTP clients.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// The limits of time.
	/// </summary>
	private readonly SourceTimeouts timeouts;

	/// <summary>
	/// The clock of the pause after a failure.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log of the app.
	/// </summary>
	private readonly ILogger<CityDocumentsCourier> logger;

	/// <summary>
	/// Lets one delivery run at a time.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// The moment before which no new attempt is made.
	/// </summary>
	private DateTimeOffset nextAttempt = DateTimeOffset.MinValue;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentsCourier"/> class.
	/// </summary>
	/// <param name="clients">Creates the two HTTP clients.</param>
	/// <param name="timeouts">The limits of time.</param>
	/// <param name="clock">The clock of the pause after a failure.</param>
	/// <param name="logger">The log of the app.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public CityDocumentsCourier(IHttpClientFactory clients, SourceTimeouts timeouts, TimeProvider clock, ILogger<CityDocumentsCourier> logger)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(timeouts);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.clients = clients;
		this.timeouts = timeouts;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region ICityDocumentsCourier Implementation
	/// <inheritdoc />
	public async Task DeliverAsync(IReadOnlyList<string> addresses, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(addresses);
		if (addresses.Count == 0 || !await gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
		{
			return;
		}

		try
		{
			if (clock.GetUtcNow() < nextAttempt)
			{
				return;
			}

			foreach (var address in addresses)
			{
				if (!await CarryAsync(address, cancellationToken).ConfigureAwait(false))
				{
					nextAttempt = clock.GetUtcNow() + PauseAfterFailure;
					return;
				}
			}

			LogDelivered(logger, addresses.Count);
		}
		finally
		{
			_ = gate.Release();
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Fetches one document from the City and sends it to the server.
	/// </summary>
	/// <param name="address">The address the server asks for.</param>
	/// <param name="cancellationToken">Cancels the two calls.</param>
	/// <returns><see langword="true"/> when the server stored the document; <see langword="false"/> after a logged failure.</returns>
	private async Task<bool> CarryAsync(string address, CancellationToken cancellationToken)
	{
		if (!Uri.TryCreate(address, UriKind.Absolute, out var source)
			|| !string.Equals(source.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
			|| !string.Equals(source.Host, CityHost, StringComparison.Ordinal)
			|| !source.IsDefaultPort
			|| source.UserInfo.Length > 0)
		{
			LogAddressRefused(logger);
			return false;
		}

		try
		{
			using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			limit.CancelAfter(timeouts.Download);
			using var city = clients.CreateClient(CityClientName);
			using var answer = await city.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
			if (!answer.IsSuccessStatusCode)
			{
				LogDownloadRefused(logger, (int)answer.StatusCode);
				return false;
			}

			var document = await ReadCappedAsync(answer.Content, limit.Token).ConfigureAwait(false);
			if (document is null || !await IsPdfAsync(document, limit.Token).ConfigureAwait(false))
			{
				LogNotADocument(logger);
				return false;
			}

			return await SendAsync(address, document, answer, cancellationToken).ConfigureAwait(false);
		}
#pragma warning disable CA1031 // Any failure of a call, of the token refresh or of reading an answer ends this attempt; only a cancel by the caller passes.
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
		{
			LogFailed(logger, exception);
			return false;
		}
	}

	/// <summary>
	/// Sends one document to the server with the headers the City sent.
	/// </summary>
	/// <param name="address">The address, as the server wrote it.</param>
	/// <param name="document">The bytes.</param>
	/// <param name="answer">The answer of the City, which holds its headers.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns><see langword="true"/> when the server stored the document.</returns>
	private async Task<bool> SendAsync(string address, byte[] document, HttpResponseMessage answer, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Put, new Uri(CityDocumentContract.Route + "?" + CityDocumentContract.UrlParameter + "=" + Uri.EscapeDataString(address), UriKind.Relative));
		request.Content = new ByteArrayContent(document);
		request.Content.Headers.ContentType = new MediaTypeHeaderValue(CityDocumentContract.MediaType);
		if (answer.Headers.ETag is { } etag)
		{
			_ = request.Headers.TryAddWithoutValidation(CityDocumentContract.ETagHeader, etag.ToString());
		}

		if (answer.Content.Headers.LastModified is { } lastModified)
		{
			_ = request.Headers.TryAddWithoutValidation(CityDocumentContract.LastModifiedHeader, lastModified.ToString("R"));
		}

		using var server = clients.CreateClient(ServerClientName);
		using var stored = await server.SendAsync(request, cancellationToken).ConfigureAwait(false);
		if (!stored.IsSuccessStatusCode)
		{
			LogUploadRefused(logger, (int)stored.StatusCode);
		}

		return stored.IsSuccessStatusCode;
	}

	/// <summary>
	/// Reads a body into memory up to the largest document.
	/// </summary>
	/// <param name="content">The body.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The bytes, or <see langword="null"/> when the body is larger.</returns>
	private static async Task<byte[]?> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken)
	{
		var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (stream.ConfigureAwait(false))
		{
			using var buffer = new MemoryStream();
			var chunk = new byte[81_920];
			int read;
			while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
			{
				if (buffer.Length + read > CityDocumentContract.MaximumDocumentBytes)
				{
					return null;
				}

				await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}

			return buffer.ToArray();
		}
	}

	/// <summary>
	/// Tells whether bytes start like a PDF.
	/// </summary>
	/// <param name="document">The bytes.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns><see langword="true"/> for a PDF.</returns>
	private static async Task<bool> IsPdfAsync(byte[] document, CancellationToken cancellationToken)
	{
		using var stream = new MemoryStream(document, writable: false);
		var content = await DocumentFingerprint.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
		return content.IsPdf;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a finished delivery.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="count">How many documents were stored.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Delivered {Count} City documents to the server")]
	private static partial void LogDelivered(ILogger logger, int count);

	/// <summary>
	/// Logs an address that is not on the City's website.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A City document was not fetched: its address is not on the City's website")]
	private static partial void LogAddressRefused(ILogger logger);

	/// <summary>
	/// Logs an answer of the City other than success, a redirect included.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="status">The HTTP status.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The City's website answered {Status} for a document")]
	private static partial void LogDownloadRefused(ILogger logger, int status);

	/// <summary>
	/// Logs an answer that is too large or not a PDF.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "An answer of the City's website is not a PDF document of an accepted size")]
	private static partial void LogNotADocument(ILogger logger);

	/// <summary>
	/// Logs a document the server did not store.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="status">The HTTP status.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The server answered {Status} to a City document")]
	private static partial void LogUploadRefused(ILogger logger, int status);

	/// <summary>
	/// Logs a call that failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Carrying a City document to the server failed")]
	private static partial void LogFailed(ILogger logger, Exception exception);
	#endregion
}
