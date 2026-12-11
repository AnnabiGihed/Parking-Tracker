using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The saved places of one account (ADR-0043), kept as one encrypted document under the purpose <c>places</c> in
///              <c>account_places</c>: the home, the work place and the favourites. One document keeps one home, one work place and at
///              most 50 favourites under a single revision, so a write that changes one place is applied on the current document
///              and never replaces the list.
/// </summary>
public sealed class AccountPlaces : EncryptedAccountResource, IEncryptedAccountResource<AccountPlaces>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPlaces"/> class for the persistence layer.
	/// </summary>
	private AccountPlaces()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPlaces"/> class.
	/// </summary>
	/// <param name="accountId">The account the places belong to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	private AccountPlaces(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: base(accountId, schemaVersion, encrypted, today)
	{
	}
	#endregion

	#region Factory Methods
	/// <inheritdoc />
	public static string GetPurpose() => "places";

	/// <inheritdoc />
	public static Result<AccountPlaces> Create(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		var check = CheckNew(accountId, schemaVersion, encrypted);
		return check.IsFailure ? Result.Failure<AccountPlaces>(check.Error) : new AccountPlaces(accountId, schemaVersion, encrypted, today);
	}
	#endregion
}
