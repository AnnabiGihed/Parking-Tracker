using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The vehicle of one account (ADR-0042, ADR-0043), kept encrypted under the purpose <c>vehicle</c> in
///              <c>account_vehicles</c>. It used to live in the payload of the profile document; it is a resource of its own, like the
///              card and the places, so its revision, its tombstone and its erasure are its own.
/// </summary>
public sealed class AccountVehicle : EncryptedAccountResource, IEncryptedAccountResource<AccountVehicle>
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountVehicle"/> class for the persistence layer.
	/// </summary>
	private AccountVehicle()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountVehicle"/> class.
	/// </summary>
	/// <param name="accountId">The account the vehicle belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	private AccountVehicle(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: base(accountId, schemaVersion, encrypted, today)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountVehicle"/> class at a given first revision.
	/// </summary>
	/// <param name="accountId">The account the vehicle belongs to.</param>
	/// <param name="revision">The first revision of the row.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document, encrypted under <paramref name="revision"/>.</param>
	/// <param name="today">The day of the write.</param>
	private AccountVehicle(UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: base(accountId, revision, schemaVersion, encrypted, today)
	{
	}
	#endregion

	#region Factory Methods
	/// <inheritdoc />
	public static string GetPurpose() => "vehicle";

	/// <inheritdoc />
	public static Result<AccountVehicle> Create(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		var check = CheckNew(accountId, schemaVersion, encrypted);
		return check.IsFailure ? Result.Failure<AccountVehicle>(check.Error) : new AccountVehicle(accountId, schemaVersion, encrypted, today);
	}

	/// <summary>
	/// Creates the vehicle row at a revision above the first: the copy of the vehicle of the old profile starts above the revision of
	/// the profile, so an <c>ETag</c> the phone holds from the profile never matches the new row.
	/// </summary>
	/// <param name="accountId">The account the vehicle belongs to.</param>
	/// <param name="revision">The first revision of the row, at least 1.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document, encrypted under <paramref name="revision"/>.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>The vehicle, or the failure of the checks of a new resource or of a revision below 1.</returns>
	public static Result<AccountVehicle> CreateAtRevision(UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		var check = CheckNew(accountId, schemaVersion, encrypted);
		if (check.IsFailure)
		{
			return Result.Failure<AccountVehicle>(check.Error);
		}

		return revision < FirstRevision
			? Result.Failure<AccountVehicle>(AccountErrors.ProfileRevisionInvalid)
			: new AccountVehicle(accountId, revision, schemaVersion, encrypted, today);
	}
	#endregion
}
