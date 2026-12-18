using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.AccountResources;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AccountPlaces"/> to <c>account_places</c> (ADR-0043): the encrypted saved places of an account, with the
///              columns that every account resource shares (see <see cref="AccountResourceConfiguration{TResource}"/>).
/// </summary>
internal sealed class AccountPlacesConfiguration : AccountResourceConfiguration<AccountPlaces>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "account_places";
	#endregion
}
