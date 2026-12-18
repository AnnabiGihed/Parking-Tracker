namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Ends an admin session on the server side: it revokes the session at the API (DELETE sessions/current) and drops the
///              entry from the store, so the refresh token stops working at once. It is used by the sign-out and by every refusal of
///              a cookie that is no longer valid (allow-list or store).
/// </summary>
public interface IAdminSessionService
{
	#region Methods
	/// <summary>
	/// Revokes the session at the API when it can, and drops it from the store whatever the API answered.
	/// </summary>
	/// <param name="sessionId">The session id of the cookie, or <see langword="null"/> when the cookie had none.</param>
	/// <param name="visitorAddress">The address of the visitor, forwarded to the API.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>A task that completes when the session is gone.</returns>
	Task EndAsync(string? sessionId, string? visitorAddress, CancellationToken cancellationToken);
	#endregion
}
