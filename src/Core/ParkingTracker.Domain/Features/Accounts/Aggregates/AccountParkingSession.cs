using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parked car of one account with its timer (ADR-0043), kept encrypted under the purpose <c>parking-session</c> in
///              <c>account_parking_sessions</c>. An account has at most one: ending the session deletes the row, so there is no history
///              and an ended session has no timer. The day of the last write lets the daily clean-up delete a session that nobody
///              touched for 30 days without reading the position.
/// </summary>
public sealed class AccountParkingSession : EncryptedAccountResource, IEncryptedAccountResource<AccountParkingSession>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountParkingSession"/> class for the persistence layer.
	/// </summary>
	private AccountParkingSession()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountParkingSession"/> class.
	/// </summary>
	/// <param name="accountId">The account the session belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	private AccountParkingSession(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: base(accountId, schemaVersion, encrypted, today)
	{
	}
	#endregion

	#region Factory Methods
	/// <inheritdoc />
	public static string GetPurpose() => "parking-session";

	/// <inheritdoc />
	public static Result<AccountParkingSession> Create(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		var check = CheckNew(accountId, schemaVersion, encrypted);
		return check.IsFailure ? Result.Failure<AccountParkingSession>(check.Error) : new AccountParkingSession(accountId, schemaVersion, encrypted, today);
	}
	#endregion
}
