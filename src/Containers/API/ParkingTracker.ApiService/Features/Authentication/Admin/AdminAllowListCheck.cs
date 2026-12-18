using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.ApiService.Features.Authentication.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The one place that decides whether the caller is on the admin allow-list: it reads the account of the <c>sub</c> claim,
///              takes the keyed hash of its Google subject and asks <see cref="AdminAllowList"/>. An empty list, a <c>sub</c> that is not
///              an account identifier (or is <see cref="Guid.Empty"/>), an unknown account and a hash that is not listed all answer
///              <see langword="false"/>. The admin policy and the owner data source mode share it, so the two rules are never copied.
/// </summary>
public sealed class AdminAllowListCheck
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
	/// Initializes a new instance of the <see cref="AdminAllowListCheck"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="allowList">The admin allow-list.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AdminAllowListCheck(IUserAccountRepository accounts, AdminAllowList allowList)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(allowList);
		this.accounts = accounts;
		this.allowList = allowList;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether the account of a caller is on the admin allow-list.
	/// </summary>
	/// <param name="user">The caller.</param>
	/// <param name="cancellationToken">Cancels the lookup.</param>
	/// <returns><see langword="true"/> when the account exists and its subject hash is on the list.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="user"/> is <see langword="null"/>.</exception>
	public async Task<bool> IsAllowListedAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(user);
		if (allowList.Count == 0 || !Guid.TryParse(user.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var accountId) || accountId == Guid.Empty)
		{
			return false;
		}

		var account = await accounts.FindByIdAsync(new UserAccountId(accountId), cancellationToken).ConfigureAwait(false);
		return account is not null && allowList.Contains(account.SubjectHash);
	}
	#endregion
}
