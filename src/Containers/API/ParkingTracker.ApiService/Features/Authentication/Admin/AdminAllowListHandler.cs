using Microsoft.AspNetCore.Authorization;

namespace ParkingTracker.ApiService.Features.Authentication.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides <see cref="AdminAllowListRequirement"/> through <see cref="AdminAllowListCheck"/>, which reads the account of
///              the <c>sub</c> claim and succeeds only when the allow-list holds the keyed hash of its Google subject. An unknown
///              account, a <c>sub</c> that is not an account identifier and a hash that is not listed all fail, so the policy answers
///              403 to a signed-in caller who is not an admin (any more) and the role claim alone never opens an admin endpoint.
/// </summary>
public sealed class AdminAllowListHandler : AuthorizationHandler<AdminAllowListRequirement>
{
	#region Fields
	/// <summary>
	/// The shared allow-list check.
	/// </summary>
	private readonly AdminAllowListCheck check;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminAllowListHandler"/> class.
	/// </summary>
	/// <param name="check">The shared allow-list check.</param>
	/// <exception cref="ArgumentNullException"><paramref name="check"/> is <see langword="null"/>.</exception>
	public AdminAllowListHandler(AdminAllowListCheck check)
	{
		ArgumentNullException.ThrowIfNull(check);
		this.check = check;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminAllowListRequirement requirement)
	{
		ArgumentNullException.ThrowIfNull(context);
		if (await check.IsAllowListedAsync(context.User).ConfigureAwait(false))
		{
			context.Succeed(requirement);
		}
	}
	#endregion
}
