using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.AccountResources;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AccountParkingSession"/> to <c>account_parking_sessions</c> (ADR-0043): the encrypted parking session of an account, with the
///              columns that every account resource shares (see <see cref="AccountResourceConfiguration{TResource}"/>).
/// </summary>
internal sealed class AccountParkingSessionConfiguration : AccountResourceConfiguration<AccountParkingSession>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "account_parking_sessions";
	#endregion
}
