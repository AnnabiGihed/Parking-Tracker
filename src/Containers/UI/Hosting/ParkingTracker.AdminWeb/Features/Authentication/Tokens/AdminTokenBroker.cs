using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.Authentication.Tokens;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IAdminTokenBroker"/> over the session store and the session endpoints of the API. A caller that finds the
///              access token near its end, or refused by the API, takes the lock of the session, looks again, and refreshes only when
///              nobody renewed the token meanwhile: two concurrent calls make one refresh. A refresh the API refuses ends the session
///              and drops its entry; a refresh that fails for the network keeps it, so the next call tries again with the same token.
///              A refresh that has started does not end with the page that needed it: the API has then spent the refresh token, so the
///              new tokens must reach the session even when nobody waits for them any more.
/// </summary>
public sealed class AdminTokenBroker : IAdminTokenBroker
{
	#region Static Instances
	/// <summary>
	/// How long before its expiry an access token counts as expired, so a call does not start with a token that dies on the way.
	/// </summary>
	private static readonly TimeSpan ExpirySkew = TimeSpan.FromSeconds(30);
	#endregion

	#region Fields
	/// <summary>
	/// The sessions.
	/// </summary>
	private readonly IAdminSessionStore store;

	/// <summary>
	/// The session endpoints of the API.
	/// </summary>
	private readonly ISessionApi api;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminTokenBroker"/> class.
	/// </summary>
	/// <param name="store">The sessions.</param>
	/// <param name="api">The session endpoints of the API.</param>
	/// <param name="clock">The clock.</param>
	public AdminTokenBroker(IAdminSessionStore store, ISessionApi api, TimeProvider clock)
	{
		this.store = store;
		this.api = api;
		this.clock = clock;
	}
	#endregion

	#region IAdminTokenBroker Implementation
	/// <inheritdoc />
	public async Task<Result<string>> GetAccessTokenAsync(string sessionId, string? visitorAddress, CancellationToken cancellationToken)
	{
		if (!store.TryGet(sessionId, out var session))
		{
			return SignedOut();
		}

		var current = session.Tokens;
		if (current.AccessTokenExpiresAt - ExpirySkew > clock.GetUtcNow())
		{
			return Result.Success(current.AccessToken);
		}

		return await RefreshAsync(sessionId, session, current.AccessToken, visitorAddress, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<Result<string>> RefreshAfterRejectionAsync(string sessionId, string rejectedAccessToken, string? visitorAddress, CancellationToken cancellationToken)
	{
		return store.TryGet(sessionId, out var session)
			? await RefreshAsync(sessionId, session, rejectedAccessToken, visitorAddress, cancellationToken).ConfigureAwait(false)
			: SignedOut();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Refreshes under the lock of the session, unless the token that was stale has been replaced while waiting.
	/// </summary>
	/// <param name="sessionId">The session id.</param>
	/// <param name="session">The session.</param>
	/// <param name="staleAccessToken">The access token the caller found expired or refused.</param>
	/// <param name="visitorAddress">The address of the visitor.</param>
	/// <param name="cancellationToken">Cancels the wait; a refresh that has started runs to its end.</param>
	/// <returns>The access token to use, or the failure.</returns>
	private async Task<Result<string>> RefreshAsync(string sessionId, AdminSession session, string staleAccessToken, string? visitorAddress, CancellationToken cancellationToken)
	{
		await session.RefreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);

		// This task owns the lock from here and releases it when it ends, which can be after the caller stopped waiting.
		return await RefreshAndReleaseGateAsync(sessionId, session, staleAccessToken, visitorAddress).WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Refreshes unless the stale token has been replaced, and releases the lock the caller took. It takes no cancellation token on
	/// purpose; the time limit of the HTTP client ends a call the API does not answer.
	/// </summary>
	/// <param name="sessionId">The session id.</param>
	/// <param name="session">The session, whose lock the caller holds.</param>
	/// <param name="staleAccessToken">The access token the caller found expired or refused.</param>
	/// <param name="visitorAddress">The address of the visitor.</param>
	/// <returns>The access token to use, or the failure.</returns>
	private async Task<Result<string>> RefreshAndReleaseGateAsync(string sessionId, AdminSession session, string staleAccessToken, string? visitorAddress)
	{
		try
		{
			var current = session.Tokens;
			if (!string.Equals(current.AccessToken, staleAccessToken, StringComparison.Ordinal))
			{
				return Result.Success(current.AccessToken);
			}

			var renewed = await api.RefreshAsync(current.RefreshToken, visitorAddress, CancellationToken.None).ConfigureAwait(false);
			if (renewed.IsFailure)
			{
				return Fail(sessionId, renewed.Error);
			}

			session.Tokens = new AdminTokens(renewed.Value.AccessToken, renewed.Value.AccessTokenExpiresAt, renewed.Value.RefreshToken);
			return Result.Success(renewed.Value.AccessToken);
		}
		finally
		{
			_ = session.RefreshGate.Release();
		}
	}

	/// <summary>
	/// Turns the failure of a refresh into the failure of the call. Only a refusal ends the session: after any other failure, such as a
	/// refresh the API could not save (409) or too many requests (429), the refresh token stays valid and the next call tries again.
	/// The caller asked for something else than a refresh, so it hears that the API is unavailable and not, for example, "conflict".
	/// </summary>
	/// <param name="sessionId">The session id.</param>
	/// <param name="error">The error of the refresh.</param>
	/// <returns>The failure.</returns>
	private Result<string> Fail(string sessionId, Error error)
	{
		if (string.Equals(error.Code, AdminApiErrors.RefusedCode, StringComparison.Ordinal))
		{
			store.Remove(sessionId);
			return SignedOut();
		}

		return Result.Failure<string>(AdminApiErrors.Unavailable());
	}

	/// <summary>
	/// Builds the failure of a call without a session.
	/// </summary>
	/// <returns>The failure.</returns>
	private static Result<string> SignedOut() => Result.Failure<string>(AdminApiErrors.SignedOut(), ResultExceptionType.AuthenticationRequired);
	#endregion
}
