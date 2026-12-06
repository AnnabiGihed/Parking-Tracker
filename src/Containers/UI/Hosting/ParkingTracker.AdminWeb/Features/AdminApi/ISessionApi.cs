using ParkingTracker.Contracts.Features.Sessions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The session endpoints of the API as the admin app uses them: the sign-in challenge whose nonce goes to Google, the
///              exchange of the Google ID token for API tokens, the refresh and the sign-out of the session. Every call carries the
///              address of the visitor, which the API's per-address limits count.
/// </summary>
public interface ISessionApi
{
	#region Methods
	/// <summary>
	/// Asks for a single-use nonce for a sign-in that is about to start.
	/// </summary>
	/// <param name="visitorAddress">The address of the visitor, or <see langword="null"/> when unknown.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The nonce and its expiry, or the failure.</returns>
	Task<Result<SignInChallengeResponse>> CreateChallengeAsync(string? visitorAddress, CancellationToken cancellationToken);

	/// <summary>
	/// Exchanges the Google ID token for the tokens of a new session.
	/// </summary>
	/// <param name="idToken">The ID token Google issued for the admin web client.</param>
	/// <param name="visitorAddress">The address of the visitor, or <see langword="null"/> when unknown.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The tokens, or the failure; a refusal is <see cref="AdminApiErrors.RefusedCode"/>.</returns>
	Task<Result<SessionResponse>> ExchangeAsync(string idToken, string? visitorAddress, CancellationToken cancellationToken);

	/// <summary>
	/// Exchanges the refresh token for the next pair of tokens; the presented token is spent.
	/// </summary>
	/// <param name="refreshToken">The refresh token of the session.</param>
	/// <param name="visitorAddress">The address of the visitor, or <see langword="null"/> when unknown.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The new tokens, or the failure; a refusal is <see cref="AdminApiErrors.RefusedCode"/>.</returns>
	Task<Result<SessionResponse>> RefreshAsync(string refreshToken, string? visitorAddress, CancellationToken cancellationToken);

	/// <summary>
	/// Revokes the session of an access token (DELETE sessions/current).
	/// </summary>
	/// <param name="accessToken">The access token of the session.</param>
	/// <param name="visitorAddress">The address of the visitor, or <see langword="null"/> when unknown.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>Success when the API answered 204, else the failure.</returns>
	Task<Result> RevokeCurrentAsync(string accessToken, string? visitorAddress, CancellationToken cancellationToken);
	#endregion
}
