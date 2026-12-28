using Microsoft.Extensions.Logging;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads and writes the encrypted rows of one account resource for the handlers (ADR-0043): it finds the account, decrypts a
///              row under the purpose of its resource, and stages the creation, replacement or deletion of a row under the condition the
///              caller names (the resource is absent, or has one revision). The document is encrypted under the revision the row will
///              have, because the cipher authenticates it. A save that loses a race, the revision being the concurrency token of a
///              replacement and the account the key of a create, is the same precondition failure and not a server error; the caller
///              reads again. A row that cannot be decrypted is logged with its purpose and nothing else, and answered without a cause.
/// </summary>
/// <typeparam name="TResource">The resource whose rows the store serves.</typeparam>
public sealed partial class ResourceStore<TResource>
	where TResource : EncryptedAccountResource, IEncryptedAccountResource<TResource>
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// The rows of the resource.
	/// </summary>
	private readonly IAccountResourceRepository<TResource> rows;

	/// <summary>
	/// Encrypts and decrypts the documents.
	/// </summary>
	private readonly IAccountResourceCipher cipher;

	/// <summary>
	/// Saves the staged rows.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ResourceStore<TResource>> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ResourceStore{TResource}"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="rows">The rows of the resource.</param>
	/// <param name="cipher">Encrypts and decrypts the documents.</param>
	/// <param name="unitOfWork">Saves the staged rows.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ResourceStore(IUserAccountRepository accounts, IAccountResourceRepository<TResource> rows, IAccountResourceCipher cipher, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<ResourceStore<TResource>> logger)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(cipher);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.accounts = accounts;
		this.rows = rows;
		this.cipher = cipher;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Finds the account of a request.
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
	/// Reads the row of an account as it is in the database now, for a request that reads it more than once to see what others
	/// saved. The row is not tracked, so it cannot be written; a deleted resource is not found.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The row, or <see langword="null"/> when the account has none or deleted it.</returns>
	public async Task<TResource?> ReadAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		var row = await rows.ReadByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		return row is { HasPayload: true } ? row : null;
	}

	/// <summary>
	/// Finds the row of an account. A deleted resource, which stays as a tombstone row to keep its revision, is not found.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The row, or <see langword="null"/> when the account has none or deleted it.</returns>
	public async Task<TResource?> FindAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		var row = await rows.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		return row is { HasPayload: true } ? row : null;
	}

	/// <summary>
	/// Decrypts a row and reads its document.
	/// </summary>
	/// <typeparam name="TDocument">The type of the plain document.</typeparam>
	/// <param name="accountId">The account the row belongs to.</param>
	/// <param name="row">The stored row.</param>
	/// <returns>The document, or <see cref="AccountResourceErrors.Unreadable"/> when the row cannot be decrypted or read; the cause is only logged.</returns>
	public Result<TDocument> Open<TDocument>(UserAccountId accountId, TResource row)
		where TDocument : class
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(row);
		var stored = EncryptedProfile.Create(row.KeyId, row.Payload);
		if (stored.IsFailure)
		{
			LogUnreadable(logger, TResource.GetPurpose(), stored.Error.Code);
			return Result.Failure<TDocument>(AccountResourceErrors.Unreadable);
		}

		var plain = cipher.Decrypt(TResource.GetPurpose(), accountId, row.Revision, row.SchemaVersion, stored.Value);
		if (plain.IsFailure)
		{
			LogUnreadable(logger, TResource.GetPurpose(), plain.Error.Code);
			return Result.Failure<TDocument>(AccountResourceErrors.Unreadable);
		}

		var document = ResourceJson.TryDeserialize<TDocument>(plain.Value);
		if (document is null)
		{
			LogUnreadable(logger, TResource.GetPurpose(), AccountResourceErrors.Unreadable.Code);
			return Result.Failure<TDocument>(AccountResourceErrors.Unreadable);
		}

		return document;
	}

	/// <summary>
	/// Stages the creation or the replacement of a row, if the write is based on what is stored.
	/// </summary>
	/// <typeparam name="TDocument">The type of the plain document.</typeparam>
	/// <param name="accountId">The account.</param>
	/// <param name="existing">The row that is stored, or <see langword="null"/> for none.</param>
	/// <param name="condition">What the write is based on.</param>
	/// <param name="schemaVersion">The schema version of the document.</param>
	/// <param name="document">The plain document.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The revision the row will have, <see cref="AccountResourceErrors.PreconditionFailed"/> when the condition does not hold, or <see cref="AccountResourceErrors.TooLarge"/>.</returns>
	public async Task<Result<long>> StageWriteAsync<TDocument>(UserAccountId accountId, TResource? existing, ResourceWriteCondition condition, int schemaVersion, TDocument document, CancellationToken cancellationToken)
		where TDocument : class
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(condition);
		var plain = ResourceJson.Serialize(document);
		if (plain.Length > EncryptedProfile.MaximumPlainBytes)
		{
			return Result.Failure<long>(AccountResourceErrors.TooLarge, ResultExceptionType.ValidationError);
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		if (condition.RequiresAbsent)
		{
			return existing is null
				? await CreateAsync(accountId, schemaVersion, plain, today, cancellationToken).ConfigureAwait(false)
				: Result.Failure<long>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
		}

		return existing is null || existing.Revision != condition.ExpectedRevision
			? Result.Failure<long>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict)
			: await ReplaceAsync(accountId, existing, schemaVersion, plain, today, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Stages the first row of an account at a revision the caller names, for a document that replaces another store of the same data.
	/// </summary>
	/// <typeparam name="TDocument">The type of the plain document.</typeparam>
	/// <param name="accountId">The account.</param>
	/// <param name="revision">The revision of the new row; the document is encrypted under it.</param>
	/// <param name="schemaVersion">The schema version of the document.</param>
	/// <param name="document">The plain document.</param>
	/// <param name="factory">Builds the row at that revision from the encrypted document.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The revision of the row, <see cref="AccountResourceErrors.TooLarge"/>, or the failure of the factory.</returns>
	public async Task<Result<long>> StageCreateAtRevisionAsync<TDocument>(UserAccountId accountId, long revision, int schemaVersion, TDocument document, Func<UserAccountId, long, int, EncryptedProfile, DateOnly, Result<TResource>> factory, CancellationToken cancellationToken)
		where TDocument : class
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(factory);
		var plain = ResourceJson.Serialize(document);
		if (plain.Length > EncryptedProfile.MaximumPlainBytes)
		{
			return Result.Failure<long>(AccountResourceErrors.TooLarge, ResultExceptionType.ValidationError);
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		var encrypted = cipher.Encrypt(TResource.GetPurpose(), accountId, revision, schemaVersion, plain);
		var created = factory(accountId, revision, schemaVersion, encrypted, today);
		if (created.IsFailure)
		{
			return Result.Failure<long>(created.Error, ResultExceptionType.ValidationError);
		}

		await rows.AddAsync(created.Value, cancellationToken).ConfigureAwait(false);
		return revision;
	}

	/// <summary>
	/// Finds the raw row of an account, a tombstone included.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The row, or <see langword="null"/> when the account has none.</returns>
	public Task<TResource?> FindRowAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		return rows.FindByIdAsync(accountId, cancellationToken);
	}

	/// <summary>
	/// Stages the deletion of a row, if it is at the revision the caller names; the row becomes a tombstone.
	/// </summary>
	/// <param name="existing">The row that is stored, or <see langword="null"/> for none.</param>
	/// <param name="expectedRevision">The revision the deletion is based on.</param>
	/// <param name="cancellationToken">Cancels the delete.</param>
	/// <returns>Success, <see cref="AccountResourceErrors.NotFound"/> when there is no row, or <see cref="AccountResourceErrors.PreconditionFailed"/> when the revision is not the stored one.</returns>
	public async Task<Result> StageDeleteAsync(TResource? existing, long expectedRevision, CancellationToken cancellationToken)
	{
		if (existing is null)
		{
			return Result.Failure(AccountResourceErrors.NotFound, ResultExceptionType.NotFound);
		}

		if (existing.Revision != expectedRevision)
		{
			return Result.Failure(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
		}

		// The row stays as a tombstone with a higher revision, so a resource that is created again never repeats a revision a client may hold.
		existing.Tombstone(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
		await rows.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
		return Result.Success();
	}

	/// <summary>
	/// Saves what is staged.
	/// </summary>
	/// <param name="cancellationToken">Cancels the save.</param>
	/// <returns>Success, <see cref="AccountResourceErrors.PreconditionFailed"/> when another write won the race, or the failure of the save.</returns>
	public async Task<Result> SaveAsync(CancellationToken cancellationToken)
	{
		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure && save.ResultExceptionType == ResultExceptionType.Conflict
			? Result.Failure(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict)
			: save;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stages the first row of the account, or the revival of the tombstone a deleted resource left, one revision above it.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="schemaVersion">The schema version of the document.</param>
	/// <param name="plain">The document as JSON.</param>
	/// <param name="today">The day of the write.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The revision the row will have, or the failure.</returns>
	private async Task<Result<long>> CreateAsync(UserAccountId accountId, int schemaVersion, byte[] plain, DateOnly today, CancellationToken cancellationToken)
	{
		var tombstone = await rows.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (tombstone is not null)
		{
			return await ReplaceAsync(accountId, tombstone, schemaVersion, plain, today, cancellationToken).ConfigureAwait(false);
		}

		var encrypted = cipher.Encrypt(TResource.GetPurpose(), accountId, EncryptedAccountResource.FirstRevision, schemaVersion, plain);
		var created = TResource.Create(accountId, schemaVersion, encrypted, today);
		if (created.IsFailure)
		{
			return Result.Failure<long>(created.Error, ResultExceptionType.ValidationError);
		}

		await rows.AddAsync(created.Value, cancellationToken).ConfigureAwait(false);
		return created.Value.Revision;
	}

	/// <summary>
	/// Stages the replacement of the stored row.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="existing">The row that is stored.</param>
	/// <param name="schemaVersion">The schema version of the document.</param>
	/// <param name="plain">The document as JSON.</param>
	/// <param name="today">The day of the write.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>The revision the row will have, or the failure.</returns>
	private async Task<Result<long>> ReplaceAsync(UserAccountId accountId, TResource existing, int schemaVersion, byte[] plain, DateOnly today, CancellationToken cancellationToken)
	{
		var encrypted = cipher.Encrypt(TResource.GetPurpose(), accountId, existing.NextRevision, schemaVersion, plain);
		var replaced = existing.Replace(schemaVersion, encrypted, today);
		if (replaced.IsFailure)
		{
			return Result.Failure<long>(replaced.Error, ResultExceptionType.ValidationError);
		}

		await rows.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
		return existing.Revision;
	}

	/// <summary>
	/// Writes the log line of a stored row that cannot be read, with its purpose and the error code and nothing of the document.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="purpose">The purpose of the resource.</param>
	/// <param name="errorCode">The code of the error.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "A stored {Purpose} cannot be read: {ErrorCode}")]
	private static partial void LogUnreadable(ILogger logger, string purpose, string errorCode);
	#endregion
}
