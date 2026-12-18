using System.Diagnostics.CodeAnalysis;
using ParkingTracker.Contracts.Features.Sessions;

namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The server-side store of the admin sessions, keyed by the random session id the cookie carries. It keeps the API tokens
///              out of the browser. It lives in memory, so a restart of the admin app signs every admin out.
/// </summary>
public interface IAdminSessionStore
{
	#region Methods
	/// <summary>
	/// Stores the tokens of a new sign-in under a new random session id.
	/// </summary>
	/// <param name="tokens">The tokens the API issued for the sign-in.</param>
	/// <returns>The session id, to put in the cookie.</returns>
	string Create(SessionResponse tokens);

	/// <summary>
	/// Finds a session that has not ended.
	/// </summary>
	/// <param name="sessionId">The session id of the cookie.</param>
	/// <param name="session">The session when found.</param>
	/// <returns><see langword="true"/> when the session exists and has not reached its end.</returns>
	bool TryGet(string? sessionId, [NotNullWhen(true)] out AdminSession? session);

	/// <summary>
	/// Drops a session.
	/// </summary>
	/// <param name="sessionId">The session id.</param>
	void Remove(string? sessionId);
	#endregion
}
