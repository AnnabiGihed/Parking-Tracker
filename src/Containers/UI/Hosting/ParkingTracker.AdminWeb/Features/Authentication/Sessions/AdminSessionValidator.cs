using System.Security.Claims;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Authentication.AllowList;

namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IAdminSessionValidator"/> over the allow-list and the session store.
/// </summary>
public sealed class AdminSessionValidator : IAdminSessionValidator
{
	#region Fields
	/// <summary>
	/// The allow-list.
	/// </summary>
	private readonly IAdminAllowList allowList;

	/// <summary>
	/// The sessions.
	/// </summary>
	private readonly IAdminSessionStore store;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminSessionValidator"/> class.
	/// </summary>
	/// <param name="allowList">The allow-list.</param>
	/// <param name="store">The sessions.</param>
	public AdminSessionValidator(IAdminAllowList allowList, IAdminSessionStore store)
	{
		this.allowList = allowList;
		this.store = store;
	}
	#endregion

	#region IAdminSessionValidator Implementation
	/// <inheritdoc />
	public bool IsValid(ClaimsPrincipal? principal)
	{
		return principal is not null
			&& allowList.Contains(principal.FindFirst(AdminClaims.Subject)?.Value)
			&& store.TryGet(principal.FindFirst(AdminClaims.SessionId)?.Value, out _);
	}
	#endregion
}
