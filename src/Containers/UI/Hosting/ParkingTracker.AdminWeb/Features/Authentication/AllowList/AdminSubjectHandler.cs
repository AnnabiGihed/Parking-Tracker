using Microsoft.AspNetCore.Authorization;
using ParkingTracker.AdminWeb.Features.Authentication;

namespace ParkingTracker.AdminWeb.Features.Authentication.AllowList;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Succeeds the <see cref="AdminSubjectRequirement"/> when the subject of the user is on the allow-list. A signed-in
///              account that is not listed fails, which the host answers with 403.
/// </summary>
public sealed class AdminSubjectHandler : AuthorizationHandler<AdminSubjectRequirement>
{
	#region Fields
	/// <summary>
	/// The allow-list.
	/// </summary>
	private readonly IAdminAllowList allowList;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminSubjectHandler"/> class.
	/// </summary>
	/// <param name="allowList">The allow-list.</param>
	public AdminSubjectHandler(IAdminAllowList allowList)
	{
		this.allowList = allowList;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminSubjectRequirement requirement)
	{
		ArgumentNullException.ThrowIfNull(context);
		if (allowList.Contains(context.User.FindFirst(AdminClaims.Subject)?.Value))
		{
			context.Succeed(requirement);
		}

		return Task.CompletedTask;
	}
	#endregion
}
