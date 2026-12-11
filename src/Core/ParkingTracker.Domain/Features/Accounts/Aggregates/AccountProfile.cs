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
///              no clock, and dispatches no domain event.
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
	/// Gets the day of the last split, or <see langword="null"/> while the profile was never split. The payload is kept 30 days from it.
	/// </summary>
	public DateOnly? MovedOn { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the profile was split into the account resources, so a write of the document is refused.
	/// </summary>
	public bool IsMoved => MovedRevision is not null;

	/// <summary>
	/// Gets the day the payload was reduced to the parts that were not split into account resources (the vehicle), or <see langword="null"/>
	/// while it still holds everything. A new split resets it.
	/// </summary>
	public DateOnly? PayloadReducedOn { get; private set; }

	/// <summary>
	/// Gets the day a maintenance pass last failed to split or reduce this profile, or <see langword="null"/> when it never failed. The
	/// pass skips a profile that failed today, so one profile that cannot be processed does not use up every pass.
	/// </summary>
	public DateOnly? MaintenanceFailedOn { get; }

	/// <summary>
	/// Gets a value indicating whether the payload holds a document: the whole one until it is reduced, then the vehicle only, and nothing
	/// when there was no vehicle.
	/// </summary>
	public bool HasPayload => Payload.Length > 0;

	/// <summary>
	/// Gets a value indicating whether the split has to run: the profile was never split, or a higher revision was written since.
	/// </summary>
	public bool NeedsSplit => MovedRevision is null || Revision > MovedRevision;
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

	/// <summary>
	/// Creates the profile of an account that has none, as one that was split already: it holds the vehicle only (ADR-0043), so no split
	/// is due and the payload is the reduced one. The document must have been encrypted under revision 1.
	/// </summary>
	/// <param name="accountId">The account the profile belongs to.</param>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The encrypted document with the vehicle.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>The profile, or a failure when the schema version is below 1.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> or <paramref name="encrypted"/> is <see langword="null"/>.</exception>
	public static Result<AccountProfile> CreateReduced(UserAccountId accountId, int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		var created = Create(accountId, schemaVersion, encrypted, today);
		if (created.IsFailure)
		{
			return created;
		}

		created.Value.MarkMoved(today);
		created.Value.PayloadReducedOn = today;
		return created;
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
	/// Records that the current revision was split into the account resources. The payload stays for 30 days.
	/// </summary>
	/// <param name="today">The day of the split.</param>
	public void MarkMoved(DateOnly today)
	{
		MovedRevision = Revision;
		MovedOn = today;
		PayloadReducedOn = null;
	}

	/// <summary>
	/// Replaces the vehicle document (ADR-0043) and raises the revision by one. The profile stays a split one: the new
	/// revision is the split revision, so no split is due. The reduction is not touched: a payload that was not reduced yet
	/// still is when it is due. The document must have been encrypted under <see cref="NextRevision"/>.
	/// </summary>
	/// <param name="schemaVersion">The schema version of the plain document.</param>
	/// <param name="encrypted">The new encrypted document.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>Success, or a failure when the schema version is below 1.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="encrypted"/> is <see langword="null"/>.</exception>
	public Result ReplaceVehicleDocument(int schemaVersion, EncryptedProfile encrypted, DateOnly today)
	{
		var replaced = Replace(schemaVersion, encrypted, today);
		if (replaced.IsFailure)
		{
			return replaced;
		}

		MovedRevision = Revision;
		MovedOn ??= today;
		return Result.Success();
	}

	/// <summary>
	/// Records that the payload cannot be reduced because it cannot be read, so the maintenance stops trying; the payload stays as it is.
	/// </summary>
	/// <param name="today">The day of the attempt.</param>
	public void KeepPayloadAsIs(DateOnly today)
	{
		PayloadReducedOn = today;
	}

	/// <summary>
	/// Tells whether the payload has to be reduced: the profile was split on a day before the cut-off and its payload still holds the parts
	/// that now live in the account resources.
	/// </summary>
	/// <param name="movedBefore">The profiles split before this day are due.</param>
	/// <returns><see langword="true"/> when the profile is moved, was split before the day and was not reduced since.</returns>
	public bool NeedsReduction(DateOnly movedBefore)
	{
		return IsMoved && MovedOn < movedBefore && PayloadReducedOn is null;
	}

	/// <summary>
	/// Replaces the payload by the document that keeps only what was not split into account resources (the vehicle), under the same
	/// revision, so the vehicle is never lost.
	/// </summary>
	/// <param name="kept">The re-encrypted document, encrypted under <see cref="Revision"/>; <see langword="null"/> when nothing is kept.</param>
	/// <param name="today">The day of the reduction.</param>
	public void ReducePayload(EncryptedProfile? kept, DateOnly today)
	{
		if (kept is null)
		{
			Payload = [];
		}
		else
		{
			KeyId = kept.KeyId;
			Payload = kept.Payload;
		}

		PayloadReducedOn = today;
	}
	#endregion
}
