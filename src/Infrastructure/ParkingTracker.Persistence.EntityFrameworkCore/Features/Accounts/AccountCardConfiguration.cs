using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.AccountResources;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AccountCard"/> to <c>account_cards</c> (ADR-0043): the encrypted residents' card of an account, with the
///              columns that every account resource shares (see <see cref="AccountResourceConfiguration{TResource}"/>).
/// </summary>
internal sealed class AccountCardConfiguration : AccountResourceConfiguration<AccountCard>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "account_cards";
	#endregion
}
