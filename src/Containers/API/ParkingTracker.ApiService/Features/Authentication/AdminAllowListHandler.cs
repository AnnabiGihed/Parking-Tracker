using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.ApiService.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides <see cref="AdminAllowListRequirement"/>: it reads the account of the <c>sub</c> claim, takes the keyed hash of
///              its Google subject and succeeds only when the allow-list holds it. An unknown account, a <c>sub</c> that is not an
///              account identifier and a hash that is not listed all fail, so the policy answers 403 to a signed-in caller who is
///              not an admin (any more) and the role claim alone never opens an admin endpoint.
/// </summary>
public sealed class AdminAllowListHandler : AuthorizationHandler<AdminAllowListRequirement>
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// The admin allow-list.
	/// </summary>
	private readonly AdminAllowList allowList;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminAllowListHandler"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="allowList">The admin allow-list.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AdminAllowListHandler(IUserAccountRepository accounts, AdminAllowList allowList)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(allowList);
		this.accounts = accounts;
		this.allowList = allowList;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminAllowListRequirement requirement)
	{
		ArgumentNullException.ThrowIfNull(context);
		if (allowList.Count == 0 || !Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var accountId) || accountId == Guid.Empty)
		{
			return;
		}

		var account = await accounts.FindByIdAsync(new UserAccountId(accountId)).ConfigureAwait(false);
		if (account is not null && allowList.Contains(account.SubjectHash))
		{
			context.Succeed(requirement);
		}
	}
	#endregion
}
