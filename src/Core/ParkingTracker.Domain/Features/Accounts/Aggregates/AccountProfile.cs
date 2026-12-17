using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Primitives;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The profile document of one account (ADR-0032), kept encrypted and opaque: the revision that the clients synchronise
///              on, the schema version of the document, the key that encrypted it and the encrypted bytes. It shares the identifier of
///              its account, so an account has at most one. Replacing the document raises the revision by one; the caller encrypts
///              under <see cref="NextRevision"/> because the revision is part of what the cipher authenticates. The aggregate holds
///              no clock, and dispatches no domain event. Since ADR-0043 it is the old home of data that moved: the card and the places
///              (the split) and the vehicle (its copy) live in rows of their own, the payload is emptied once they are copied, and the
///              table is dropped by a later release.
/// </summary>
public sealed class AccountProfile : LightweightAggregateRoot<UserAccountId>
{
	#region Constants
	/// <summary>
	/// The revision of a profile that was written once.
	/// </summary>
	public const long FirstRevision = 1;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the revision of the document, 1 for the first write; a write that is based on an older revision is refused by the store.
	/// </summary>
	public long Revision { get; private set; }

	/// <summary>
	/// Gets the schema version of the plain document.
	/// </summary>
	public int SchemaVersion { get; private set; }

	/// <summary>
	/// Gets the identifier of the key that encrypted the payload.
	/// </summary>
	public string KeyId { get; private set; } = default!;

	/// <summary>
	/// Gets the encrypted document.
	/// </summary>
	public byte[] Payload { get; private set; } = default!;

	/// <summary>
	/// Gets the day of the last write, to the day.
	/// </summary>
	public DateOnly UpdatedOn { get; private set; }

	/// <summary>
	/// Gets the revision that the next replacement gets, the one to encrypt it under.
	/// </summary>
	public long NextRevision => Revision + 1;

	/// <summary>
	/// Gets the revision that was split into the account resources (ADR-0043), or <see langword="null"/> while the profile was never split.
	/// </summary>
	public long? MovedRevision { get; private set; }

	/// <summary>
	/// Gets the day of the last split, or <see langword="null"/> while the profile was never split.
	/// </summary>
	public DateOnly? MovedOn { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the profile was split into the account resources, so a write of the document is refused.
	/// </summary>
	public bool IsMoved => MovedRevision is not null;

	/// <summary>
	/// Gets the day the payload was emptied after everything in it was copied into the account resources, or <see langword="null"/> while
	/// it still holds the document. A new split resets it.
	/// </summary>
	public DateOnly? PayloadReducedOn { get; private set; }

	/// <summary>
	/// Gets the day a maintenance pass last failed to move this profile, or <see langword="null"/> when it never failed. The
	/// pass skips a profile that failed today, so one profile that cannot be processed does not use up every pass.
	/// </summary>
	public DateOnly? MaintenanceFailedOn { get; }

	/// <summary>
	/// Gets a value indicating whether the payload still holds the document, which is not yet copied into the account resources.
	/// </summary>
	public bool HasPayload => Payload.Length > 0;

	/// <summary>
	/// Gets a value indicating whether the split has to run: the profile was never split, or a higher revision was written since.
	/// </summary>
	public bool NeedsSplit => MovedRevision is null || Revision > MovedRevision;

	/// <summary>
	/// Gets a value indicating whether the profile still has to be moved into the account resources: it needs the split, or its payload still
	/// holds a document (the vehicle, which has no part in the split of the card and the places, is copied from it).
	/// </summary>
	public bool NeedsMove => NeedsSplit || HasPayload;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountProfile"/> class for the persistence layer.
	/// </summary>
	private AccountProfile()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountProfile"/> class.
	/// </summary>
	/// <param name="accountId">The account the profile belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	private AccountProfile(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: base(accountId)
	{
		Revision = FirstRevision;
		SchemaVersion = schemaVersion;
		KeyId = encrypted.KeyId;
		Payload = encrypted.Payload;
		UpdatedOn = today;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the profile of an account that has none, at revision 1. The document must have been encrypted under revision 1.
	/// </summary>
	/// <param name="accountId">The account the profile belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>The profile, or a failure when the schema version is below 1.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> or <paramref name="encrypted"/> is <see langword="null"/>.</exception>
	public static Result<AccountProfile> Create(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(encrypted);
		return schemaVersion < 1
			? Result.Failure<AccountProfile>(AccountErrors.ProfileSchemaVersionInvalid)
			: new AccountProfile(accountId, schemaVersion, encrypted, today);
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Replaces the document and raises the revision by one. The document must have been encrypted under <see cref="NextRevision"/>.
	/// </summary>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The new encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>Success, or a failure when the schema version is below 1.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="encrypted"/> is <see langword="null"/>.</exception>
	public Result Replace(int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(encrypted);
		if (schemaVersion < 1)
		{
			return Result.Failure(AccountErrors.ProfileSchemaVersionInvalid);
		}

		Revision++;
		SchemaVersion = schemaVersion;
		KeyId = encrypted.KeyId;
		Payload = encrypted.Payload;
		UpdatedOn = today;
		return Result.Success();
	}

	/// <summary>
	/// Records that the current revision was split into the account resources.
	/// </summary>
	/// <param name="today">The day of the split.</param>
	public void MarkMoved(DateOnly today)
	{
		MovedRevision = Revision;
		MovedOn = today;
		PayloadReducedOn = null;
	}

	/// <summary>
	/// Empties the payload once everything it held has been copied into the account resources (ADR-0043): the card and the places by the
	/// split, the vehicle by its copy. The row stays, as a moved profile with nothing left to move, until the table is dropped.
	/// </summary>
	/// <param name="today">The day the payload was emptied.</param>
	public void ClearPayload(DateOnly today)
	{
		Payload = [];
		PayloadReducedOn = today;
	}
	#endregion
}
