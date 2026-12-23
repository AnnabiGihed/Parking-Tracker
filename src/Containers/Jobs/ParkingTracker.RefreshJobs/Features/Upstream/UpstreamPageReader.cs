using System.Text;
using Microsoft.Extensions.Options;
using ParkingTracker.Infrastructure.Upstream.Features.Documents;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads one page of an upstream service for a download: one attempt under the limit of time of the call, with at most
///              two requests in flight per host (the wait counts toward the limit). A success status gives the body, read up to the
///              size limit; 408, 429 and 5xx are <c>Unavailable</c> (transient); any other status is <c>Refused</c>; a body over
///              the limit is <c>Refresh.ResponseTooLarge</c>. The failures of the network and of the limit come from
///              <see cref="SourceHttp"/>.
/// </summary>
public sealed class UpstreamPageReader : ICityDocumentReader
{
	#region Constants
	/// <summary>
	/// The size of the buffer the body is read with.
	/// </summary>
	private const int BufferSize = 81_920;
	#endregion

	#region Fields
	/// <summary>
	/// Makes the client of the upstream services.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// Limits the requests in flight to one host.
	/// </summary>
	private readonly UpstreamHostGate gate;

	/// <summary>
	/// The largest body read, in bytes.
	/// </summary>
	private readonly long maxResponseBytes;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="UpstreamPageReader"/> class.
	/// </summary>
	/// <param name="clients">Makes the client of the upstream services.</param>
	/// <param name="gate">Limits the requests in flight to one host.</param>
	/// <param name="options">The settings of the host.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public UpstreamPageReader(IHttpClientFactory clients, UpstreamHostGate gate, IOptions<RefreshJobsOptions> options)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(gate);
		ArgumentNullException.ThrowIfNull(options);
		this.clients = clients;
		this.gate = gate;
		maxResponseBytes = options.Value.Upstream.MaxResponseBytes;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public DateTimeOffset? DeliveredAtUtc => null;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads one page.
	/// </summary>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The request address.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The body and its size, or a <c>Timeout</c>, <c>Unavailable</c>, <c>Refused</c> or <c>ResponseTooLarge</c> failure.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public Task<Result<UpstreamPage>> ReadAsync(SourceCall call, string address, CancellationToken cancellationToken)
	{
		return ReadAsync(call, address, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), cancellationToken);
	}

	/// <summary>
	/// Reads one page with request headers of its own, for a service that takes a token in a header; the rules are those of
	/// <see cref="ReadAsync(SourceCall, string, CancellationToken)"/>.
	/// </summary>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The request address.</param>
	/// <param name="headers">The headers to send, by name; a value is never logged.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The body and its size, or a <c>Timeout</c>, <c>Unavailable</c>, <c>Refused</c> or <c>ResponseTooLarge</c> failure.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public Task<Result<UpstreamPage>> ReadAsync(SourceCall call, string address, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(call);
		ArgumentNullException.ThrowIfNull(address);
		ArgumentNullException.ThrowIfNull(headers);
		var client = clients.CreateClient(UpstreamHttpRegistration.UpstreamClientName);
		return SourceHttp.RunAsync(call, token => SendAsync(client, call, address, headers, token), cancellationToken);
	}

	/// <summary>
	/// Reads one document and fingerprints it, with the same client, the same places per host, the same status rules and the same size
	/// limit as a page; the bytes are not kept after the fingerprint.
	/// </summary>
	/// <param name="request">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The fingerprint with the headers, or a <c>Timeout</c>, <c>Unavailable</c>, <c>Refused</c> or <c>ResponseTooLarge</c> failure.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public Task<Result<UpstreamDocument>> ReadDocumentAsync(SourceCall request, string address, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(address);
		var client = clients.CreateClient(UpstreamHttpRegistration.UpstreamClientName);
		return SourceHttp.RunAsync(request, token => SendDocumentAsync(client, request, address, token), cancellationToken);
	}

	/// <summary>
	/// Reads one document and keeps its bytes next to its fingerprint, for a caller that must read the content (the City sector
	/// builder). It uses the same client, places per host, status rules and size limit as <see cref="ReadDocumentAsync"/>.
	/// </summary>
	/// <param name="request">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The bytes with the fingerprint, or a <c>Timeout</c>, <c>Unavailable</c>, <c>Refused</c> or <c>ResponseTooLarge</c> failure.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public Task<Result<UpstreamDocumentFile>> ReadDocumentFileAsync(SourceCall request, string address, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(address);
		var client = clients.CreateClient(UpstreamHttpRegistration.UpstreamClientName);
		return SourceHttp.RunAsync(request, token => SendDocumentFileAsync(client, request, address, token), cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Waits for a place at the host, sends the request, reads the body up to the size limit and fingerprints it.
	/// </summary>
	/// <param name="client">The client.</param>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the request when the limit is reached.</param>
	/// <returns>The document with its bytes, or the failure.</returns>
	private async Task<Result<UpstreamDocumentFile>> SendDocumentFileAsync(HttpClient client, SourceCall call, string address, CancellationToken cancellationToken)
	{
		using var place = await gate.EnterAsync(new Uri(address), cancellationToken).ConfigureAwait(false);
		using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		var status = (int)response.StatusCode;
		if (!response.IsSuccessStatusCode)
		{
			return IsTransient(status)
				? Result.Failure<UpstreamDocumentFile>(SourceFailures.HttpStatus(call.Source, call.What, status))
				: Result.Failure<UpstreamDocumentFile>(RefreshFailures.Refused(call.Source, call.What, status));
		}

		var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (stream.ConfigureAwait(false))
		{
			using var limited = new LimitedStream(stream, maxResponseBytes);
			using var buffer = new MemoryStream();
			try
			{
				await limited.CopyToAsync(buffer, BufferSize, cancellationToken).ConfigureAwait(false);
			}
			catch (LimitedStream.LimitExceededException)
			{
				return Result.Failure<UpstreamDocumentFile>(RefreshFailures.ResponseTooLarge);
			}

			var bytes = buffer.ToArray();
			using var again = new MemoryStream(bytes, writable: false);
			var content = await DocumentFingerprint.ReadAsync(again, cancellationToken).ConfigureAwait(false);
			return new UpstreamDocumentFile(bytes, new UpstreamDocument(content, HeaderText(response, "ETag"), HeaderText(response, "Last-Modified")));
		}
	}

	/// <summary>
	/// Waits for a place at the host, sends the request and reads the body.
	/// </summary>
	/// <param name="client">The client.</param>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The request address.</param>
	/// <param name="headers">The headers to send.</param>
	/// <param name="cancellationToken">Cancels the request when the limit is reached.</param>
	/// <returns>The page, or the failure.</returns>
	private async Task<Result<UpstreamPage>> SendAsync(HttpClient client, SourceCall call, string address, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
	{
		using var place = await gate.EnterAsync(new Uri(address), cancellationToken).ConfigureAwait(false);
		using var request = new HttpRequestMessage(HttpMethod.Get, address);
		foreach (var (name, value) in headers)
		{
			_ = request.Headers.TryAddWithoutValidation(name, value);
		}

		using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		var status = (int)response.StatusCode;
		if (!response.IsSuccessStatusCode)
		{
			return IsTransient(status)
				? Result.Failure<UpstreamPage>(SourceFailures.HttpStatus(call.Source, call.What, status))
				: Result.Failure<UpstreamPage>(RefreshFailures.Refused(call.Source, call.What, status));
		}

		return await ReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the body up to the size limit.
	/// </summary>
	/// <param name="response">The response.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The page, or the too-large failure.</returns>
	private async Task<Result<UpstreamPage>> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (stream.ConfigureAwait(false))
		{
			using var buffer = new MemoryStream();
			var chunk = new byte[BufferSize];
			int read;
			while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
			{
				if (buffer.Length + read > maxResponseBytes)
				{
					return Result.Failure<UpstreamPage>(RefreshFailures.ResponseTooLarge);
				}

				await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}

			return new UpstreamPage(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length), buffer.Length);
		}
	}

	/// <summary>
	/// Waits for a place at the host, sends the request and fingerprints the body.
	/// </summary>
	/// <param name="client">The client.</param>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the request when the limit is reached.</param>
	/// <returns>The document, or the failure.</returns>
	private async Task<Result<UpstreamDocument>> SendDocumentAsync(HttpClient client, SourceCall call, string address, CancellationToken cancellationToken)
	{
		using var place = await gate.EnterAsync(new Uri(address), cancellationToken).ConfigureAwait(false);
		using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		var status = (int)response.StatusCode;
		if (!response.IsSuccessStatusCode)
		{
			return IsTransient(status)
				? Result.Failure<UpstreamDocument>(SourceFailures.HttpStatus(call.Source, call.What, status))
				: Result.Failure<UpstreamDocument>(RefreshFailures.Refused(call.Source, call.What, status));
		}

		var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (stream.ConfigureAwait(false))
		{
			// The size limit is enforced while reading, so an endless body never reaches the hash.
			using var limited = new LimitedStream(stream, maxResponseBytes);
			try
			{
				var content = await DocumentFingerprint.ReadAsync(limited, cancellationToken).ConfigureAwait(false);
				return new UpstreamDocument(content, HeaderText(response, "ETag"), HeaderText(response, "Last-Modified"));
			}
			catch (LimitedStream.LimitExceededException)
			{
				return Result.Failure<UpstreamDocument>(RefreshFailures.ResponseTooLarge);
			}
		}
	}

	/// <summary>
	/// Reads one header of a response as text.
	/// </summary>
	/// <param name="response">The HTTP response.</param>
	/// <param name="name">The name of the header, for example ETag.</param>
	/// <returns>The header value, or <see langword="null"/> when the header is absent.</returns>
	private static string? HeaderText(HttpResponseMessage response, string name)
	{
		return response.Headers.NonValidated.TryGetValues(name, out var values) || response.Content.Headers.NonValidated.TryGetValues(name, out values)
			? values.ToString()
			: null;
	}

	/// <summary>
	/// Tells whether a status says the service is busy or down, so that a later run may succeed.
	/// </summary>
	/// <param name="status">The HTTP status code.</param>
	/// <returns><see langword="true"/> for 408, 429 and 5xx.</returns>
	private static bool IsTransient(int status) => status is 408 or 429 or >= 500;
	#endregion
}
