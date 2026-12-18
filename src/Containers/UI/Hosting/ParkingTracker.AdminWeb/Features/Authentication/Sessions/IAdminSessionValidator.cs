using System.Security.Claims;

namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides whether a signed-in principal still has the right to use the app: its subject is on the allow-list and its
///              server-side session exists and has not ended. The cookie checks it on every request and the circuit on every
///              revalidation.
/// </summary>
public interface IAdminSessionValidator
{
	#region Methods
	/// <summary>
	/// Tells whether the principal may still use the app.
	/// </summary>
	/// <param name="principal">The principal of the cookie or the circuit.</param>
	/// <returns><see langword="true"/> when the subject is listed and the session exists.</returns>
	bool IsValid(ClaimsPrincipal? principal);
	#endregion
}
