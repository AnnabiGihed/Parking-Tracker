namespace ParkingTracker.AdminWeb.Features.Authentication.AllowList;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tells whether a Google subject may use the admin app. It is checked at sign-in, on every request and on every
///              revalidation of a circuit, so an account that leaves the list loses access at its next request.
/// </summary>
public interface IAdminAllowList
{
	#region Methods
	/// <summary>
	/// Tells whether the subject is on the allow-list.
	/// </summary>
	/// <param name="subject">The raw Google subject, or <see langword="null"/> when the account has none.</param>
	/// <returns><see langword="true"/> when the subject is listed.</returns>
	bool Contains(string? subject);
	#endregion
}
