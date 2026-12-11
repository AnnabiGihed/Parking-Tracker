using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads and writes the vehicle, the one part of the profile that has no row of its own (ADR-0043): it lives in the payload of
///              <c>account_profiles</c>, encrypted with the <c>profile</c> purpose under the revision of the profile, which is also the
///              revision of the vehicle resource. Every access splits the profile first when it still needs it, so the card and the places
///              of an old profile are not lost under the new write. A payload that is damaged for good counts as no document: the read is a not-found and a write replaces it. A write keeps the rest of the payload as it is (what is not reduced yet
///              waits for its reduction) and a deletion keeps the moment of the clear, so an old app that composes the profile sees it.
///              The profile of an account that has none is created as one that was split already.
/// </summary>
public sealed class VehicleStore
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// The encrypted profiles.
	/// </summary>
	private readonly IAccountProfileRepository profiles;

	/// <summary>
	/// Encrypts and decrypts the document of the payload.
	/// </summary>
	private readonly IProfileCipher cipher;

	/// <summary>
	/// Splits the profile on first access.
	/// </summary>
	private readonly ProfileSplitter splitter;

	/// <summary>
	/// Saves the staged profile.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleStore"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="profiles">The encrypted profiles.</param>
	/// <param name="cipher">Encrypts and decrypts the document of the payload.</param>
	/// <param name="splitter">Splits the profile on first access.</param>
	/// <param name="unitOfWork">Saves the staged profile.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public VehicleStore(IUserAccountRepository accounts, IAccountProfileRepository profiles, IProfileCipher cipher, ProfileSplitter splitter, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(profiles);
		ArgumentNullException.ThrowIfNull(cipher);
		ArgumentNullException.ThrowIfNull(splitter);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.accounts = accounts;
		this.profiles = profiles;
		this.cipher = cipher;
		this.splitter = splitter;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Finds the account of an access token.
	/// </summary>
	/// <param name="accountId">The identifier from the subject of the access token.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The identifier of the account, or an authentication failure when the identifier is empty or the account no longer exists, so the old access token of an erased account stops working.</returns>
	public async Task<Result<UserAccountId>> FindAccountAsync(Guid accountId, CancellationToken cancellationToken)
	{
		if (accountId == Guid.Empty)
		{
			return Result.Failure<UserAccountId>(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var account = await accounts.FindByIdAsync(new UserAccountId(accountId), cancellationToken).ConfigureAwait(false);
		return account is null
			? Result.Failure<UserAccountId>(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired)
			: account.Id;
	}

	/// <summary>
	/// Splits the profile when it needs it and reads the vehicle of its payload.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The state, or the failure of the split or of reading the payload.</returns>
	public async Task<Result<VehicleState>> LoadAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		var split = await splitter.SplitAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (split.IsFailure)
		{
			return Result.Failure<VehicleState>(split.Error, split.ResultExceptionType);
		}

		var profile = await profiles.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (profile is not { HasPayload: true })
		{
			return new VehicleState(profile, null, null);
		}

		var stored = EncryptedProfile.Create(profile.KeyId, profile.Payload);
		if (stored.IsFailure)
		{
			return Damaged(profile);
		}

		var plain = cipher.Decrypt(accountId, profile.Revision, profile.SchemaVersion, stored.Value);
		if (plain.IsFailure)
		{
			// A key that is not configured can come back, so it stays a failure; a payload that is damaged for good is no document.
			return plain.Error == ProfileErrors.Unreadable ? Damaged(profile) : Result.Failure<VehicleState>(plain.Error);
		}

		var document = ProfileDocumentJson.TryDeserialize(plain.Value);
		return document is null ? Damaged(profile) : new VehicleState(profile, document, document.Vehicle);
	}

	/// <summary>
	/// Stores the vehicle if the write is based on what is stored.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="vehicle">The vehicle.</param>
	/// <param name="condition">Create the vehicle, or replace the one at a named revision.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The new revision, or the failure.</returns>
	public async Task<Result<ResourceRevision>> SaveAsync(UserAccountId accountId, ProfileVehicleSection vehicle, ResourceWriteCondition condition, CancellationToken cancellationToken)
	{
		var state = await LoadAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (state.IsFailure)
		{
			return Result.Failure<ResourceRevision>(state.Error, state.ResultExceptionType);
		}

		if (!IsBasedOnStored(state.Value, condition))
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
		}

		var document = (state.Value.Document ?? EmptyDocument()) with { Vehicle = vehicle, Cleared = ClearedWithoutVehicle(state.Value.Document) };
		return await WriteAsync(accountId, state.Value.Profile, document, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Deletes the vehicle if it is at the revision the caller names; the moment of the clear stays in the payload.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="expectedRevision">The revision the deletion is based on.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>Success, or the failure.</returns>
	public async Task<Result> DeleteAsync(UserAccountId accountId, long expectedRevision, CancellationToken cancellationToken)
	{
		var state = await LoadAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (state.IsFailure)
		{
			return Result.Failure(state.Error, state.ResultExceptionType);
		}

		if (state.Value.Vehicle is null)
		{
			return Result.Failure(AccountResourceErrors.NotFound, ResultExceptionType.NotFound);
		}

		if (state.Value.Profile!.Revision != expectedRevision)
		{
			return Result.Failure(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
		}

		var document = state.Value.Document! with { Vehicle = null, Cleared = ClearedWith(state.Value.Document, clock.GetUtcNow()) };
		var written = await WriteAsync(accountId, state.Value.Profile, document, cancellationToken).ConfigureAwait(false);
		return written.IsFailure ? Result.Failure(written.Error, written.ResultExceptionType) : Result.Success();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether the write is based on what is stored: a create needs no vehicle, a replacement needs the named revision of one.
	/// </summary>
	/// <param name="state">What is stored.</param>
	/// <param name="condition">The condition of the write.</param>
	/// <returns><see langword="true"/> when the write may go on.</returns>
	private static bool IsBasedOnStored(VehicleState state, ResourceWriteCondition condition)
	{
		if (state.IsDamaged)
		{
			// The payload holds no vehicle that could be replaced, so the write may create one or name the revision it read.
			return condition.RequiresAbsent || state.Profile!.Revision == condition.ExpectedRevision;
		}

		return condition.RequiresAbsent
			? state.Vehicle is null
			: state.Vehicle is not null && state.Profile!.Revision == condition.ExpectedRevision;
	}

	/// <summary>
	/// Builds the state of a profile whose payload is damaged for good: no document, no vehicle.
	/// </summary>
	/// <param name="profile">The profile.</param>
	/// <returns>The state, flagged as damaged.</returns>
	private static VehicleState Damaged(AccountProfile profile)
	{
		return new VehicleState(profile, null, null, true);
	}

	/// <summary>
	/// Builds the document of an account whose payload holds nothing but the vehicle.
	/// </summary>
	/// <returns>The empty document.</returns>
	private static ProfileDocument EmptyDocument()
	{
		return new ProfileDocument(ProfileDocument.SupportedSchemaVersion, null, null, new ProfileFavouritesSection(DateTimeOffset.UnixEpoch, []), null, null, null);
	}

	/// <summary>
	/// Keeps the clears of the other sections and drops the one of the vehicle, which a new vehicle replaces.
	/// </summary>
	/// <param name="document">The current document, or <see langword="null"/>.</param>
	/// <returns>The cleared sections, or <see langword="null"/> when none is left.</returns>
	private static ProfileClearedSections? ClearedWithoutVehicle(ProfileDocument? document)
	{
		var cleared = document?.Cleared;
		return cleared is null || (cleared.Home is null && cleared.Work is null && cleared.Card is null)
			? null
			: cleared with { Vehicle = null };
	}

	/// <summary>
	/// Records the moment the vehicle was cleared next to the clears of the other sections.
	/// </summary>
	/// <param name="document">The current document.</param>
	/// <param name="at">The moment of the clear.</param>
	/// <returns>The cleared sections.</returns>
	private static ProfileClearedSections ClearedWith(ProfileDocument? document, DateTimeOffset at)
	{
		return (document?.Cleared ?? new ProfileClearedSections(null, null, null, null)) with { Vehicle = at };
	}

	/// <summary>
	/// Encrypts the document under the next revision and stores it: a new profile for an account that has none, the replacement otherwise.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="profile">The profile row, or <see langword="null"/>.</param>
	/// <param name="document">The document to store.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The new revision, or the failure.</returns>
	private async Task<Result<ResourceRevision>> WriteAsync(UserAccountId accountId, AccountProfile? profile, ProfileDocument document, CancellationToken cancellationToken)
	{
		var plain = ProfileDocumentJson.Serialize(document);
		if (plain.Length > EncryptedProfile.MaximumPlainBytes)
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.TooLarge, ResultExceptionType.ValidationError);
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		var revision = profile is null ? await CreateAsync(accountId, document.SchemaVersion, plain, today, cancellationToken).ConfigureAwait(false) : await ReplaceAsync(accountId, profile, document.SchemaVersion, plain, today, cancellationToken).ConfigureAwait(false);
		if (revision.IsFailure)
		{
			return Result.Failure<ResourceRevision>(revision.Error, revision.ResultExceptionType);
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		if (save.IsSuccess)
		{
			return new ResourceRevision(revision.Value);
		}

		return save.ResultExceptionType == ResultExceptionType.Conflict
			? Result.Failure<ResourceRevision>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict)
			: Result.Failure<ResourceRevision>(save.Error, save.ResultExceptionType);
	}

	/// <summary>
	/// Stages the first profile of an account, as one that was split already.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="schemaVersion">The schema version of the document.</param>
	/// <param name="plain">The document as JSON.</param>
	/// <param name="today">The day of the write.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The revision the profile will have, or the failure.</returns>
	private async Task<Result<long>> CreateAsync(UserAccountId accountId, int schemaVersion, byte[] plain, DateOnly today, CancellationToken cancellationToken)
	{
		var encrypted = cipher.Encrypt(accountId, AccountProfile.FirstRevision, schemaVersion, plain);
		var created = AccountProfile.CreateReduced(accountId, schemaVersion, encrypted, today);
		if (created.IsFailure)
		{
			return Result.Failure<long>(created.Error, ResultExceptionType.ValidationError);
		}

		await profiles.AddAsync(created.Value, cancellationToken).ConfigureAwait(false);
		return created.Value.Revision;
	}

	/// <summary>
	/// Stages the replacement of the document of the stored profile.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="profile">The stored profile.</param>
	/// <param name="schemaVersion">The schema version of the document.</param>
	/// <param name="plain">The document as JSON.</param>
	/// <param name="today">The day of the write.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The revision the profile will have, or the failure.</returns>
	private async Task<Result<long>> ReplaceAsync(UserAccountId accountId, AccountProfile profile, int schemaVersion, byte[] plain, DateOnly today, CancellationToken cancellationToken)
	{
		var encrypted = cipher.Encrypt(accountId, profile.NextRevision, schemaVersion, plain);
		var replaced = profile.ReplaceVehicleDocument(schemaVersion, encrypted, today);
		if (replaced.IsFailure)
		{
			return Result.Failure<long>(replaced.Error, ResultExceptionType.ValidationError);
		}

		await profiles.UpdateAsync(profile, cancellationToken).ConfigureAwait(false);
		return profile.Revision;
	}
	#endregion
}
