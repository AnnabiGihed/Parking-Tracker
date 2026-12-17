using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Primitives;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The shape every encrypted account resource of ADR-0043 shares (the card, the places and the parking session): one
///              row per  account that shares the identifier of the account, the revision that clients write against, the schema
///              version of the plain  document, the key that encrypted it and the encrypted bytes. Replacing or deleting the
///              document raises the revision by one (a deleted resource stays as a tombstone row); the caller  encrypts under <see
///              cref="NextRevision"/> because the cipher authenticates the revision together with the purpose of the  resource, so
///              a payload cannot move to another resource, account, revision or schema version. The base type is not mapped  to a
///              table: each resource maps its own. The aggregate holds no clock, and dispatches no domain event.
/// </summary>
public abstract class EncryptedAccountResource : LightweightAggregateRoot<UserAccountId>
{
	#region Constants
	/// <summary>
	/// The revision of a resource that was written once.
	/// </summary>
	public const long FirstRevision = 1;

	/// <summary>
	/// The schema version of the plain documents of the account resources; the only one so far.
	/// </summary>
	public const int DocumentSchemaVersion = 1;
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
	/// Gets a value indicating whether the row holds a document. A deleted resource keeps its row as a tombstone with an
	/// empty payload,
	/// so the revision goes on rising and a client that holds an old entity tag can never match a resource that was created again.
	/// </summary>
	public bool HasPayload => Payload.Length > 0;

	/// <summary>
	/// Gets the revision that the next replacement gets, the one to encrypt it under.
	/// </summary>
	public long NextRevision => Revision + 1;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="EncryptedAccountResource"/> class for the persistence layer.
	/// </summary>
	protected EncryptedAccountResource()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EncryptedAccountResource"/> class at revision 1.
	/// </summary>
	/// <param name="accountId">The account the resource belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document, encrypted under revision 1.</param>
	/// <param name="today">The day of the write.</param>
	protected EncryptedAccountResource(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: base(accountId)
	{
		Revision = FirstRevision;
		SchemaVersion = schemaVersion;
		KeyId = encrypted.KeyId;
		Payload = encrypted.Payload;
		UpdatedOn = today;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="EncryptedAccountResource"/> class at a revision above the first, for a document that
	/// replaces another store of the same data (the vehicle copied out of the old profile), so a client's older <c>ETag</c> never matches.
	/// </summary>
	/// <param name="accountId">The account the resource belongs to.</param>
	/// <param name="revision">The first revision of the row.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document, encrypted under <paramref name="revision"/>.</param>
	/// <param name="today">The day of the write.</param>
	protected EncryptedAccountResource(UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
		: this(accountId, schemaVersion, encrypted, today)
	{
		Revision = revision;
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
	/// Deletes the document and raises the revision by one: the row stays as a tombstone, so a resource that is created again gets a
	/// revision above the deleted one.
	/// </summary>
	/// <param name="today">The day of the deletion.</param>
	public void Tombstone(DateOnly today)
	{
		Revision++;
		Payload = [];
		UpdatedOn = today;
	}
	#endregion

	#region Protected Methods
	/// <summary>
	/// Checks the arguments that every resource shares before it creates itself.
	/// </summary>
	/// <param name="accountId">The account the resource belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document.</param>
	/// <returns>Success, or a failure when the schema version is below 1.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> or <paramref name="encrypted"/> is <see langword="null"/>.</exception>
	protected static Result CheckNew(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(encrypted);
		return schemaVersion < 1 ? Result.Failure(AccountErrors.ProfileSchemaVersionInvalid) : Result.Success();
	}
	#endregion
}
