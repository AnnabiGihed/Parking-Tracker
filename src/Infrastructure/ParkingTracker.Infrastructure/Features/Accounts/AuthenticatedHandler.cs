using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Adds the bearer token to every request of the signed-in user (ADR-0015). When the API answers 401 it asks the refresher for a
///              new token and sends the request once more; a second 401 is returned as it is. Without a session no request is sent and the
///              answer is a 401. When the token cannot be refreshed because the network or the server failed, the handler throws
///              <see cref="TokenRefreshException"/>, which the client reports with the reason. When the retry is refused as well, no
///              refresh can fix the session and the tokens are deleted, so that the app asks for a sign-in. A request with a body is retried only
///              when the body fits in <see cref="MaxRetryBodyBytes"/>: it is buffered before the first send and copied into the retry.
///              A larger body, or one that cannot be read twice, is sent once and its 401 is returned as it is. A request is only ever sent
///              as the account that was signed in when it started: when another sign-in came in between it is not sent (again), and its 401
///              is reported as a <see cref="TokenRefreshException"/>, because a 401 would make the app sign the new account out.
/// </summary>
internal sealed partial class AuthenticatedHandler : DelegatingHandler
{
	#region Constants
	/// <summary>
	/// The largest body, in bytes, that is kept in memory so that the request can be sent again after a 401 (64 KB).
	/// </summary>
	internal const int MaxRetryBodyBytes = 64 * 1024;
	#endregion

	#region Fields
	/// <summary>
	/// Gives and renews the access token.
	/// </summary>
	private readonly AccessTokenRefresher refresher;

	/// <summary>
	/// Tells when the session could not be ended.
	/// </summary>
	private readonly ILogger<AuthenticatedHandler> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AuthenticatedHandler"/> class.
	/// </summary>
	/// <param name="refresher">Gives and renews the access token.</param>
	/// <param name="logger">Tells when the session could not be ended.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public AuthenticatedHandler(AccessTokenRefresher refresher, ILogger<AuthenticatedHandler> logger)
	{
		ArgumentNullException.ThrowIfNull(refresher);
		ArgumentNullException.ThrowIfNull(logger);
		this.refresher = refresher;
		this.logger = logger;
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var version = refresher.SessionVersion;
		var first = await refresher.GetAccessTokenAsync(version, cancellationToken).ConfigureAwait(false);
		if (first.IsFailure)
		{
			return Unauthorized(request, first.Error);
		}

		using var retry = await CloneForRetryAsync(request, cancellationToken).ConfigureAwait(false);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", first.Value);
		var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		if (response.StatusCode != HttpStatusCode.Unauthorized)
		{
			return response;
		}

		if (retry is null)
		{
			ThrowIfSessionChanged(version, response);
			return response;
		}

		response.Dispose();
		var second = await refresher.RefreshAfterRejectionAsync(version, first.Value, cancellationToken).ConfigureAwait(false);
		if (second.IsFailure)
		{
			return Unauthorized(request, second.Error);
		}

		retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", second.Value);
		var retried = await base.SendAsync(retry, cancellationToken).ConfigureAwait(false);
		if (retried.StatusCode == HttpStatusCode.Unauthorized)
		{
			// A token that was just refreshed is refused too: no refresh can fix this session, so the user signs in again (mandatory sign-in).
			await EndSessionAsync(second.Value, cancellationToken).ConfigureAwait(false);
			ThrowIfSessionChanged(version, retried);
		}

		return retried;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Keeps a 401 of an earlier session from being read as the end of the present one.
	/// </summary>
	/// <param name="requestVersion">The version of the session when the request started.</param>
	/// <param name="refused">The 401 answer, disposed when the exception is thrown.</param>
	/// <exception cref="TokenRefreshException">Thrown when another sign-in replaced the session of the request.</exception>
	private void ThrowIfSessionChanged(long requestVersion, HttpResponseMessage refused)
	{
		if (refresher.SessionVersion == requestVersion)
		{
			return;
		}

		refused.Dispose();
		throw new TokenRefreshException(AccountErrors.SessionChanged());
	}

	/// <summary>
	/// Ends the session after a refused fresh token. A secure storage that cannot be written is logged and the 401 is still returned, so
	/// the caller sees the refusal and not an exception from the pipeline.
	/// </summary>
	/// <param name="refusedAccessToken">The access token the API refused.</param>
	/// <param name="cancellationToken">Cancels the wait and the delete.</param>
	/// <returns>A task that completes when the session ended or the failure was logged.</returns>
	private async Task EndSessionAsync(string refusedAccessToken, CancellationToken cancellationToken)
	{
		try
		{
			await refresher.EndSessionAsync(refusedAccessToken, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			LogSessionNotEnded(logger, exception);
		}
	}

	/// <summary>
	/// Answers a request that cannot be authenticated: a 401 when the user is signed out, an exception when the network failed.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="error">Why no token could be had.</param>
	/// <returns>The 401 answer.</returns>
	/// <exception cref="TokenRefreshException">Thrown when the failure is not that the user is signed out.</exception>
	private static HttpResponseMessage Unauthorized(HttpRequestMessage request, Error error)
	{
		if (!string.Equals(error.Code, AccountErrors.NotSignedInCode, StringComparison.Ordinal))
		{
			throw new TokenRefreshException(error);
		}

		return new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request };
	}

	/// <summary>
	/// Copies a request so that it can be sent a second time, with a copy of its body when it has one that can be kept in memory.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to cancel the reading of the body.</param>
	/// <returns>A task with the copy, or <see langword="null"/> when the body cannot be sent twice.</returns>
	private static async Task<HttpRequestMessage?> CloneForRetryAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		if (request.Content is null)
		{
			return CloneWithoutBody(request);
		}

		var body = await TryBufferBodyAsync(request.Content, cancellationToken).ConfigureAwait(false);
		if (body is null)
		{
			return null;
		}

		var copy = CloneWithoutBody(request);
		copy.Content = body;
		return copy;
	}

	/// <summary>
	/// Buffers a body of at most <see cref="MaxRetryBodyBytes"/> bytes and copies it, with its content headers, into a new body.
	/// </summary>
	/// <param name="content">The body of the request; once buffered it is sent from memory.</param>
	/// <param name="cancellationToken">A token to cancel the reading of the body.</param>
	/// <returns>A task with the copy, or <see langword="null"/> when the body is too large or cannot be buffered.</returns>
	private static async Task<ByteArrayContent?> TryBufferBodyAsync(HttpContent content, CancellationToken cancellationToken)
	{
		if (!CanBufferWithoutConsuming(content))
		{
			return null;
		}

		try
		{
			await content.LoadIntoBufferAsync(MaxRetryBodyBytes, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException)
		{
			// The body is larger than the limit or could not be read; it is sent once, as before, and a 401 is returned as it is.
			return null;
		}

		var bytes = await content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
		var copy = new ByteArrayContent(bytes);
		foreach (var header in content.Headers)
		{
			_ = copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
		}

		return copy;
	}

	/// <summary>
	/// Tells whether a body can be buffered without risking the first send: its length is known and within the limit, or it is content
	/// that is serialised again when a buffering attempt stops at the limit (such as JSON or text).
	/// </summary>
	/// <param name="content">The body of the request.</param>
	/// <returns><see langword="true"/> when buffering is tried; <see langword="false"/> when the request is only sent once.</returns>
	private static bool CanBufferWithoutConsuming(HttpContent content)
	{
		var length = content.Headers.ContentLength;
		if (length is not null)
		{
			return length <= MaxRetryBodyBytes;
		}

		// A stream of unknown length cannot be rewound: a buffering attempt that stopped at the limit would leave nothing to send.
		return content is not StreamContent and not MultipartContent;
	}

	/// <summary>
	/// Copies a request without its body.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The copy, with the same method, address, version, headers and options.</returns>
	private static HttpRequestMessage CloneWithoutBody(HttpRequestMessage request)
	{
		var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version, VersionPolicy = request.VersionPolicy };
		foreach (var header in request.Headers)
		{
			_ = copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
		}

		IDictionary<string, object?> options = copy.Options;
		foreach (var option in request.Options)
		{
			options[option.Key] = option.Value;
		}

		return copy;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that the tokens refused by the API could not be deleted.
	/// </summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">The failure of the secure storage.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The session could not be ended after the API refused a fresh token; the 401 is returned.")]
	private static partial void LogSessionNotEnded(ILogger logger, Exception exception);
	#endregion
}
