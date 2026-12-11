using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The residents' card of one account (ADR-0043), kept encrypted under the purpose <c>card</c> in <c>account_cards</c>. It is
///              the card section of the profile document, moved into a resource of its own so a phone writes it without a copy of the
///              rest.
/// </summary>
public sealed class AccountCard : EncryptedAccountResource, IEncryptedAccountResource<AccountCard>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountCard"/> class for the persistence layer.
	/// </summary>
	private AccountCard()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountCard"/> class.
	/// </summary>
	/// <param name="accountId">The account the card belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	private AccountCard(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: base(accountId, schemaVersion, encrypted, today)
	{
	}
	#endregion

	#region Factory Methods
	/// <inheritdoc />
	public static string GetPurpose() => "card";

	/// <inheritdoc />
	public static Result<AccountCard> Create(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		var check = CheckNew(accountId, schemaVersion, encrypted);
		return check.IsFailure ? Result.Failure<AccountCard>(check.Error) : new AccountCard(accountId, schemaVersion, encrypted, today);
	}
	#endregion
}
