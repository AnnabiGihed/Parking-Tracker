using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.Authentication.Tokens;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Gives the access token of an admin session and renews it. Renewal runs under the lock of the session, because the
///              refresh token is single use and a reused one revokes the whole family at the API.
/// </summary>
public interface IAdminTokenBroker
{
	#region Methods
	/// <summary>
	/// Gives the access token of a session, renewing it first when it is about to expire.
	/// </summary>
	/// <param name="sessionId">The session id of the cookie.</param>
	/// <param name="visitorAddress">The address of the visitor, forwarded to the API on a refresh.</param>
	/// <param name="cancellationToken">Cancels the wait of the caller; a renewal that has started runs to its end.</param>
	/// <returns>The access token, <see cref="ParkingTracker.AdminWeb.Features.AdminApi.AdminApiErrors.SignedOutCode"/> when the session is gone or the API refused to renew it, or <see cref="ParkingTracker.AdminWeb.Features.AdminApi.AdminApiErrors.UnavailableCode"/> when the renewal failed and can be tried again.</returns>
	Task<Result<string>> GetAccessTokenAsync(string sessionId, string? visitorAddress, CancellationToken cancellationToken);

	/// <summary>
	/// Renews the access token after the API refused it with 401, unless another caller already renewed it.
	/// </summary>
	/// <param name="sessionId">The session id of the cookie.</param>
	/// <param name="rejectedAccessToken">The access token the API refused.</param>
	/// <param name="visitorAddress">The address of the visitor, forwarded to the API.</param>
	/// <param name="cancellationToken">Cancels the wait of the caller; a renewal that has started runs to its end.</param>
	/// <returns>The new access token, or the failure.</returns>
	Task<Result<string>> RefreshAfterRejectionAsync(string sessionId, string rejectedAccessToken, string? visitorAddress, CancellationToken cancellationToken);
	#endregion
}
