using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.Sessions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The one place that refreshes the session (ADR-0015). Callers that need a token while a refresh runs wait for it and share its
///              result, so the single-use refresh token is spent once. The access token is renewed shortly before it expires, or when the API
///              refused it. A refresh that the API rejects (401) deletes the tokens, which is one of two ways the app signs out by itself; a
///              network error or a server error keeps the tokens, and an access token that is still valid is used meanwhile. An access
///              token the API refuses right after a refresh ends the session as well (<see cref="EndSessionAsync"/>). A sign-in and a
///              sign-out write the tokens here too, so a refresh of the old session cannot overwrite the new one, and a request that began
///              before a sign-in never gets a token of the account that signed in (<see cref="SessionVersion"/>). A refresh that has started
///              does not end with the request that needed it: the API accepts the refresh token once and revokes the session when it is
///              presented again, so the new tokens must be saved even when nobody waits for them any more.
/// </summary>
internal sealed partial class AccessTokenRefresher : IDisposable
{
	#region Static Instances
	/// <summary>
	/// How long before its expiry an access token counts as expired, so that a request does not arrive after it ended.
	/// </summary>
	internal static readonly TimeSpan ExpirySkew = TimeSpan.FromSeconds(60);

	/// <summary>
	/// The longest a refresh waits for the API, whoever still waits for the refresh. It is longer than the time limit of the HTTP client of the
	/// app (20 seconds), so it only ends a call that this limit did not.
	/// </summary>
	internal static readonly TimeSpan RefreshLimit = TimeSpan.FromSeconds(30);
	#endregion

	#region Fields
	/// <summary>
	/// Lets one refresh run at a time.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);

	/// <summary>
	/// Creates the HTTP clients to the API.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// Where the tokens are kept.
	/// </summary>
	private readonly ISessionTokenStore store;

	/// <summary>
	/// The clock that tells when an access token expires.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The logger, which never gets a token.
	/// </summary>
	private readonly ILogger<AccessTokenRefresher> logger;

	/// <summary>
	/// The number of sign-ins since the app started; read outside the gate, written under it.
	/// </summary>
	private long sessionVersion;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the version of the session. It changes at every sign-in and stays the same when the tokens are refreshed; a request reads it when it
	/// starts and passes it back, so that it is only ever sent as the account it was made for.
	/// </summary>
	internal long SessionVersion => Interlocked.Read(ref sessionVersion);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccessTokenRefresher"/> class.
	/// </summary>
	/// <param name="clients">Creates the HTTP clients to the API.</param>
	/// <param name="store">Where the tokens are kept.</param>
	/// <param name="clock">The clock that tells when an access token expires.</param>
	/// <param name="logger">The logger, which never gets a token.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public AccessTokenRefresher(IHttpClientFactory clients, ISessionTokenStore store, TimeProvider clock, ILogger<AccessTokenRefresher> logger)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.clients = clients;
		this.store = store;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => gate.Dispose();
	#endregion

	#region Internal Methods
	/// <summary>
	/// Saves the tokens of a sign-in as the new session. Waits for a running refresh of the old session, whose result it replaces.
	/// </summary>
	/// <param name="tokens">The tokens of the account that signed in.</param>
	/// <param name="cancellationToken">Cancels the wait and the save.</param>
	/// <returns>A task that completes when the tokens are saved.</returns>
	internal async Task StartSessionAsync(SessionTokens tokens, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			// Before the save: a request that starts between the two waits at the gate and must count as part of the new session.
			_ = Interlocked.Increment(ref sessionVersion);
			await store.SaveAsync(tokens, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			gate.Release();
		}
	}

	/// <summary>
	/// Deletes the tokens when the user signs out or deletes the account. Waits for a running refresh, which would otherwise save them again.
	/// </summary>
	/// <param name="cancellationToken">Cancels the wait and the delete.</param>
	/// <returns>A task that completes when the tokens are gone.</returns>
	internal async Task ForgetSessionAsync(CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await store.ClearAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			gate.Release();
		}
	}

	/// <summary>
	/// Gets an access token for a request, refreshing it first when it is about to expire.
	/// </summary>
	/// <param name="requestVersion">The <see cref="SessionVersion"/> when the request started.</param>
	/// <param name="cancellationToken">Cancels the wait; a refresh that has started runs to its end.</param>
	/// <returns>A task with the token, or a failure: <see cref="AccountErrors.NotSignedInCode"/> when there is no session, <see cref="AccountErrors.SessionChangedCode"/> when another sign-in replaced it, a network or server failure when the refresh could not be made and the token had already expired.</returns>
	internal Task<Result<string>> GetAccessTokenAsync(long requestVersion, CancellationToken cancellationToken) =>
		EnsureAsync(requestVersion, rejectedAccessToken: null, cancellationToken);

	/// <summary>
	/// Gets a new access token after the API refused one. When another caller already replaced it, that one is returned and no second refresh is made.
	/// </summary>
	/// <param name="requestVersion">The <see cref="SessionVersion"/> when the request started.</param>
	/// <param name="rejectedAccessToken">The access token the API refused.</param>
	/// <param name="cancellationToken">Cancels the wait; a refresh that has started runs to its end.</param>
	/// <returns>A task with the token, or a failure as for <see cref="GetAccessTokenAsync"/>.</returns>
	internal Task<Result<string>> RefreshAfterRejectionAsync(long requestVersion, string rejectedAccessToken, CancellationToken cancellationToken) =>
		EnsureAsync(requestVersion, rejectedAccessToken, cancellationToken);

	/// <summary>
	/// Deletes the tokens after the API refused an access token that had just been refreshed, which no refresh can fix. Nothing is deleted
	/// when another caller has already replaced the token, because that session may be fine.
	/// </summary>
	/// <param name="refusedAccessToken">The access token the API refused.</param>
	/// <param name="cancellationToken">Cancels the wait and the delete.</param>
	/// <returns>A task that completes when the tokens are gone or were found replaced.</returns>
	internal async Task EndSessionAsync(string refusedAccessToken, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			var tokens = await store.GetAsync(cancellationToken).ConfigureAwait(false);
			if (tokens is not null && string.Equals(tokens.AccessToken, refusedAccessToken, StringComparison.Ordinal))
			{
				await store.ClearAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			gate.Release();
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Returns a usable access token, refreshing under the gate when there is none.
	/// </summary>
	/// <param name="requestVersion">The <see cref="SessionVersion"/> when the request started.</param>
	/// <param name="rejectedAccessToken">The token the API refused, or <see langword="null"/> when none was.</param>
	/// <param name="cancellationToken">Cancels the wait; a refresh that has started runs to its end.</param>
	/// <returns>A task with the token, or a failure.</returns>
	private async Task<Result<string>> EnsureAsync(long requestVersion, string? rejectedAccessToken, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);

		// This task owns the gate from here and releases it when it ends, which can be after the caller stopped waiting.
		var ensuring = EnsureAndReleaseGateAsync(requestVersion, rejectedAccessToken, cancellationToken);

		try
		{
			return await ensuring.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!ensuring.IsCanceled)
		{
			LogFailureWhenItEnds(ensuring);
			throw;
		}
	}

	/// <summary>
	/// Logs the failure of a refresh that nobody waits for any more, such as a secure storage that cannot be written: the phone then keeps a
	/// spent refresh token and is signed out later, and no caller is left to report why.
	/// </summary>
	/// <param name="abandoned">The refresh whose caller stopped waiting.</param>
	private void LogFailureWhenItEnds(Task abandoned)
	{
		_ = abandoned.ContinueWith(
			faulted => LogAbandonedRefreshFailed(logger, faulted.Exception?.GetBaseException()),
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	/// <summary>
	/// Returns a usable access token, refreshing when there is none, and releases the gate the caller took.
	/// </summary>
	/// <param name="requestVersion">The <see cref="SessionVersion"/> when the request started.</param>
	/// <param name="rejectedAccessToken">The token the API refused, or <see langword="null"/> when none was.</param>
	/// <param name="cancellationToken">Cancels the work until the refresh starts; it does not reach the refresh.</param>
	/// <returns>A task with the token, or a failure.</returns>
	private async Task<Result<string>> EnsureAndReleaseGateAsync(long requestVersion, string? rejectedAccessToken, CancellationToken cancellationToken)
	{
		try
		{
			var tokens = await store.GetAsync(cancellationToken).ConfigureAwait(false);
			if (tokens is null)
			{
				return Result.Failure<string>(AccountErrors.NotSignedIn());
			}

			if (requestVersion != SessionVersion)
			{
				return Result.Failure<string>(AccountErrors.SessionChanged());
			}

			var now = clock.GetUtcNow();
			if (IsUsable(tokens, rejectedAccessToken, now))
			{
				return Result.Success(tokens.AccessToken);
			}

			cancellationToken.ThrowIfCancellationRequested();
			return await RefreshAsync(tokens, rejectedAccessToken, now).ConfigureAwait(false);
		}
		finally
		{
			gate.Release();
		}
	}

	/// <summary>
	/// Tells whether the saved access token can be sent as it is: not the refused one, and not about to expire.
	/// </summary>
	/// <param name="tokens">The saved tokens.</param>
	/// <param name="rejectedAccessToken">The token the API refused, or <see langword="null"/>.</param>
	/// <param name="now">The current moment.</param>
	/// <returns><see langword="true"/> when no refresh is needed.</returns>
	private static bool IsUsable(SessionTokens tokens, string? rejectedAccessToken, DateTimeOffset now)
	{
		var isRefused = string.Equals(tokens.AccessToken, rejectedAccessToken, StringComparison.Ordinal);
		return !isRefused && tokens.AccessTokenExpiresAt - now > ExpirySkew;
	}

	/// <summary>
	/// Trades the refresh token for new tokens and saves them; deletes the tokens when the API rejects the refresh token. It takes no
	/// cancellation token on purpose: once the API has exchanged the refresh token, the one on the phone is spent.
	/// </summary>
	/// <param name="tokens">The saved tokens.</param>
	/// <param name="rejectedAccessToken">The token the API refused, or <see langword="null"/>.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>A task with the new access token, or a failure.</returns>
	private async Task<Result<string>> RefreshAsync(SessionTokens tokens, string? rejectedAccessToken, DateTimeOffset now)
	{
		var refreshed = await ExchangeAsync(tokens.RefreshToken).ConfigureAwait(false);
		if (refreshed.IsSuccess)
		{
			var value = refreshed.Value;

			// No time limit here: a save that was given up could still write after a sign-out, and one that was cut short would lose the only
			// refresh token that works.
			await store.SaveAsync(new SessionTokens(value.AccessToken, value.AccessTokenExpiresAt, value.RefreshToken), CancellationToken.None).ConfigureAwait(false);
			return Result.Success(value.AccessToken);
		}

		if (string.Equals(refreshed.Error.Code, AccountErrors.RefusedCode, StringComparison.Ordinal))
		{
			await store.ClearAsync(CancellationToken.None).ConfigureAwait(false);
			return Result.Failure<string>(AccountErrors.NotSignedIn());
		}

		// Not rejected, so the session stays: an access token that has not ended yet is still good for this request.
		var canUseCurrent = rejectedAccessToken is null && tokens.AccessTokenExpiresAt > now;
		return canUseCurrent ? Result.Success(tokens.AccessToken) : Result.Failure<string>(refreshed.Error);
	}

	/// <summary>
	/// Sends the refresh token to the API and waits at most <see cref="RefreshLimit"/> for the new tokens.
	/// </summary>
	/// <param name="refreshToken">The refresh token, which the API accepts once.</param>
	/// <returns>A task with the new session, or a failure; <see cref="AccountErrors.NetworkCode"/> when the limit ran out.</returns>
	private async Task<Result<SessionResponse>> ExchangeAsync(string refreshToken)
	{
		using var limit = new CancellationTokenSource(RefreshLimit, clock);
		var api = new SessionApiClient(clients.CreateClient(SessionApiClient.ClientName));
		try
		{
			return await api.RefreshAsync(refreshToken, limit.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (limit.IsCancellationRequested)
		{
			return Result.Failure<SessionResponse>(AccountErrors.Network());
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that a refresh failed after its caller stopped waiting.
	/// </summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A token refresh failed after the request that needed it stopped waiting.")]
	private static partial void LogAbandonedRefreshFailed(ILogger logger, Exception? exception);
	#endregion
}
