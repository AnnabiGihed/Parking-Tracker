using Microsoft.Extensions.Logging;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Moves the profile document of an account into the rows of its resources (ADR-0043), in one save: the card and the places
///              (the split), the vehicle (its copy), and then it empties the payload, so nothing but an empty, moved row is left to drop
///              with the table. The daily pass and the first access to <c>/me/card</c>, <c>/me/places</c> or <c>/me/vehicle</c> use it,
///              so the move is the same from either side, and it runs in the API host because only that host holds the profile key. It
///              is idempotent: a profile with nothing left to move is left alone, and a split that runs again after a higher revision
///              was written changes a part of the rows only when the profile's part is newer than the row's, so it never overwrites what
///              the new app wrote since. The vehicle is copied only when the account has no vehicle row at all, a tombstone included, so
///              the table wins over the old payload and a deleted vehicle does not come back. A payload that is damaged for good (the
///              authentication tag does not match, or it is too short to hold one) cannot be moved: the profile is marked as moved without
///              rows, its payload is emptied because nobody can read it, and the cause is logged without any of the document. A key that
///              is unknown, and a payload that decrypts but is not a document this release reads (a newer schema), are failures that leave
///              the profile and its payload as they are, because the key can be back, or the newer release can read it, and the document
///              would be lost. The copied vehicle gets the revision of the profile plus one, so an <c>ETag</c> the phone holds from the
///              profile never matches it. A vehicle row that exists wins, unless the profile's vehicle is newer (an older release wrote it
///              after a rollback): then it replaces the row and raises its revision. A save that loses a race with another move starts
///              again once, and finds the profile moved.
/// </summary>
public sealed partial class ProfileSplitter
{
	#region Fields
	/// <summary>
	/// The encrypted profiles.
	/// </summary>
	private readonly IAccountProfileRepository profiles;

	/// <summary>
	/// Decrypts the profile document.
	/// </summary>
	private readonly IProfileCipher profileCipher;

	/// <summary>
	/// The card rows.
	/// </summary>
	private readonly ResourceStore<AccountCard> cards;

	/// <summary>
	/// The places rows.
	/// </summary>
	private readonly ResourceStore<AccountPlaces> places;

	/// <summary>
	/// The vehicle rows.
	/// </summary>
	private readonly ResourceStore<AccountVehicle> vehicles;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ProfileSplitter> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ProfileSplitter"/> class.
	/// </summary>
	/// <param name="profiles">The encrypted profiles.</param>
	/// <param name="profileCipher">Decrypts the profile document.</param>
	/// <param name="cards">The card rows.</param>
	/// <param name="places">The places rows.</param>
	/// <param name="vehicles">The vehicle rows.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ProfileSplitter(IAccountProfileRepository profiles, IProfileCipher profileCipher, ResourceStore<AccountCard> cards, ResourceStore<AccountPlaces> places, ResourceStore<AccountVehicle> vehicles, TimeProvider clock, ILogger<ProfileSplitter> logger)
	{
		ArgumentNullException.ThrowIfNull(profiles);
		ArgumentNullException.ThrowIfNull(profileCipher);
		ArgumentNullException.ThrowIfNull(cards);
		ArgumentNullException.ThrowIfNull(places);
		ArgumentNullException.ThrowIfNull(vehicles);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.profiles = profiles;
		this.profileCipher = profileCipher;
		this.cards = cards;
		this.places = places;
		this.vehicles = vehicles;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Moves the profile of an account into its resource rows when it still needs it.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the split.</param>
	/// <returns><see langword="true"/> when the profile was moved now, <see langword="false"/> when there was nothing to move, or the failure of the save (a precondition failure when another write won the race; the next run splits again).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> is <see langword="null"/>.</exception>
	public async Task<Result<bool>> SplitAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		var first = await MoveAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (first.IsSuccess || first.Error != AccountResourceErrors.PreconditionFailed)
		{
			return first;
		}

		// Another move of the same account (the daily pass or another request) saved first. Its rows are committed, so start again from a
		// clean context: the profile is then moved and nothing is left to do, and the user never sees a conflict for it.
		profiles.DiscardPendingChanges();
		return await MoveAsync(accountId, cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes one attempt to move the profile of an account.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>The outcome of <see cref="SplitAsync"/> for this attempt.</returns>
	private async Task<Result<bool>> MoveAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		var profile = await profiles.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (profile is null || !profile.NeedsMove)
		{
			return false;
		}

		ProfileDocument? document = null;
		if (profile.HasPayload)
		{
			var read = Read(accountId, profile);
			if (read.IsFailure)
			{
				// A missing key can come back with the next deploy, so the profile stays unsplit and the next pass tries again.
				return Result.Failure<bool>(read.Error, read.ResultExceptionType);
			}

			document = read.Value.Document;
		}

		if (document is not null)
		{
			// The card and the places of a profile that was moved already are in their rows; a card that was deleted since must not come back.
			var staged = profile.NeedsSplit
				? await StageRowsAsync(accountId, document, cancellationToken).ConfigureAwait(false)
				: Result.Success();
			if (staged.IsSuccess)
			{
				staged = await StageVehicleAsync(accountId, profile, document, cancellationToken).ConfigureAwait(false);
			}

			if (staged.IsFailure)
			{
				return Result.Failure<bool>(staged.Error, staged.ResultExceptionType);
			}
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		if (profile.NeedsSplit)
		{
			profile.MarkMoved(today);
		}

		profile.ClearPayload(today);
		await profiles.UpdateAsync(profile, cancellationToken).ConfigureAwait(false);

		// The profile, the card, the places and the vehicle share one unit of work, so this one save commits everything that was staged, or nothing.
		var save = await cards.SaveAsync(cancellationToken).ConfigureAwait(false);
		if (save.IsFailure)
		{
			return Result.Failure<bool>(save.Error, save.ResultExceptionType);
		}

		return true;
	}

	/// <summary>
	/// Decrypts and reads the document of a profile.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="profile">The stored profile.</param>
	/// <returns>
	/// The document; <see langword="null"/> inside a success when the payload is damaged for good (the authentication tag does not match, or
	/// it is not a document), which the caller moves without rows; a failure when the key is unknown or the failure is not a damaged
	/// payload, which the caller retries. The cause is logged.
	/// </returns>
	private Result<ReadOutcome> Read(UserAccountId accountId, AccountProfile profile)
	{
		var stored = EncryptedProfile.Create(profile.KeyId, profile.Payload);
		if (stored.IsFailure)
		{
			LogUnreadable(logger, stored.Error.Code);
			return Result.Success(new ReadOutcome(null));
		}

		var plain = profileCipher.Decrypt(accountId, profile.Revision, profile.SchemaVersion, stored.Value);
		if (plain.IsFailure)
		{
			LogUnreadable(logger, plain.Error.Code);
			return plain.Error == ProfileErrors.Unreadable ? Result.Success(new ReadOutcome(null)) : Result.Failure<ReadOutcome>(plain.Error, plain.ResultExceptionType);
		}

		var document = ProfileDocumentJson.TryDeserialize(plain.Value);
		if (document is null)
		{
			// The tag matched, so the bytes are what was stored: a newer release may read them, so they are kept and the failure is recorded.
			LogUnsupported(logger, ProfileErrors.DocumentUnsupported.Code);
			return Result.Failure<ReadOutcome>(ProfileErrors.DocumentUnsupported);
		}

		return Result.Success(new ReadOutcome(document));
	}

	/// <summary>
	/// Stages the card and the places that the profile document has newer than the rows.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="document">The profile document.</param>
	/// <param name="cancellationToken">Cancels the staging.</param>
	/// <returns>Success, or the failure of reading an existing row.</returns>
	private async Task<Result> StageRowsAsync(UserAccountId accountId, ProfileDocument document, CancellationToken cancellationToken)
	{
		var cardRow = await cards.FindAsync(accountId, cancellationToken).ConfigureAwait(false);
		StoredCard? currentCard = null;
		if (cardRow is not null)
		{
			var opened = cards.Open<StoredCard>(accountId, cardRow);
			if (opened.IsFailure)
			{
				return Result.Failure(opened.Error);
			}

			currentCard = opened.Value;
		}

		if (document.Card is not null && (currentCard is null || currentCard.UpdatedAt < document.Card.UpdatedAt))
		{
			var write = await cards.StageWriteAsync(accountId, cardRow, ConditionOf(cardRow), EncryptedAccountResource.DocumentSchemaVersion, ProfileSectionMapper.ToStoredCard(document.Card), cancellationToken).ConfigureAwait(false);
			if (write.IsFailure)
			{
				return Result.Failure(write.Error, write.ResultExceptionType);
			}
		}

		return await StagePlacesAsync(accountId, document, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Stages the home, the work place and the favourites that the profile document has newer than the row.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="document">The profile document.</param>
	/// <param name="cancellationToken">Cancels the staging.</param>
	/// <returns>Success, or the failure of reading the existing row.</returns>
	private async Task<Result> StagePlacesAsync(UserAccountId accountId, ProfileDocument document, CancellationToken cancellationToken)
	{
		var row = await places.FindAsync(accountId, cancellationToken).ConfigureAwait(false);
		var current = StoredPlaces.Empty;
		if (row is not null)
		{
			var opened = places.Open<StoredPlaces>(accountId, row);
			if (opened.IsFailure)
			{
				return Result.Failure(opened.Error);
			}

			current = opened.Value;
		}

		var merged = Merge(current, document);
		if (ReferenceEquals(merged, current))
		{
			return Result.Success();
		}

		var write = await places.StageWriteAsync(accountId, row, ConditionOf(row), EncryptedAccountResource.DocumentSchemaVersion, merged, cancellationToken).ConfigureAwait(false);
		return write.IsFailure ? Result.Failure(write.Error, write.ResultExceptionType) : Result.Success();
	}

	/// <summary>
	/// Stages the vehicle of the profile document as a row, when the account has no vehicle row yet.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="profile">The stored profile, whose revision the copied row starts above.</param>
	/// <param name="document">The profile document.</param>
	/// <param name="cancellationToken">Cancels the staging.</param>
	/// <returns>Success, or the failure of staging the row.</returns>
	private async Task<Result> StageVehicleAsync(UserAccountId accountId, AccountProfile profile, ProfileDocument document, CancellationToken cancellationToken)
	{
		if (document.Vehicle is null)
		{
			return Result.Success();
		}

		var row = await vehicles.FindRowAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			// Above the revision of the profile, so an ETag the phone holds from the profile never matches the new row.
			var created = await vehicles.StageCreateAtRevisionAsync(accountId, profile.Revision + 1, EncryptedAccountResource.DocumentSchemaVersion, document.Vehicle, AccountVehicle.CreateAtRevision, cancellationToken).ConfigureAwait(false);
			return created.IsFailure ? Result.Failure(created.Error, created.ResultExceptionType) : Result.Success();
		}

		var newer = IsNewerThanRow(accountId, row, document.Vehicle);
		if (newer.IsFailure || !newer.Value)
		{
			return newer.IsFailure ? Result.Failure(newer.Error, newer.ResultExceptionType) : Result.Success();
		}

		// An older release wrote the vehicle after the row was made (a rollback): the newer one wins and the revision rises.
		LogNewerVehicle(logger);
		var write = await vehicles.StageWriteAsync(accountId, row, ResourceWriteCondition.ForRevision(row.Revision), EncryptedAccountResource.DocumentSchemaVersion, document.Vehicle, cancellationToken).ConfigureAwait(false);
		return write.IsFailure ? Result.Failure(write.Error, write.ResultExceptionType) : Result.Success();
	}

	/// <summary>
	/// Tells whether the vehicle of the profile was written after the vehicle row: by its moment when the row holds a vehicle, by its day
	/// when the row is a tombstone (which keeps only the day of the delete).
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="row">The stored vehicle row, a tombstone included.</param>
	/// <param name="candidate">The vehicle of the profile.</param>
	/// <returns>Whether the profile's vehicle is newer, or the failure of reading the row.</returns>
	private Result<bool> IsNewerThanRow(UserAccountId accountId, AccountVehicle row, ProfileVehicleSection candidate)
	{
		if (!row.HasPayload)
		{
			return DateOnly.FromDateTime(candidate.UpdatedAt.UtcDateTime) > row.UpdatedOn;
		}

		var opened = vehicles.Open<ProfileVehicleSection>(accountId, row);
		return opened.IsFailure
			? Result.Failure<bool>(opened.Error, opened.ResultExceptionType)
			: opened.Value.UpdatedAt < candidate.UpdatedAt;
	}

	/// <summary>
	/// Takes each part of the profile document that is newer than the stored one.
	/// </summary>
	/// <param name="current">The stored places.</param>
	/// <param name="document">The profile document.</param>
	/// <returns>The merged places; the same instance when nothing is newer.</returns>
	private static StoredPlaces Merge(StoredPlaces current, ProfileDocument document)
	{
		var merged = current;
		if (document.Home is { } home && IsNewer(current.HomeAt, home.UpdatedAt))
		{
			merged = merged with { Places = merged.Places with { Home = ProfileSectionMapper.ToPlace(home) }, HomeAt = home.UpdatedAt };
		}

		if (document.Work is { } work && IsNewer(current.WorkAt, work.UpdatedAt))
		{
			merged = merged with { Places = merged.Places with { Work = ProfileSectionMapper.ToPlace(work) }, WorkAt = work.UpdatedAt };
		}

		var favourites = document.Favourites;
		if (IsNewer(current.FavouritesAt, favourites.UpdatedAt))
		{
			var items = favourites.Places.Take(PlacesEditor.MaximumFavourites)
				.Select(place => new FavouriteDocument(Guid.NewGuid(), place.Label, place.Latitude, place.Longitude, place.AddressText))
				.ToList();
			merged = merged with { Places = merged.Places with { Favourites = items }, FavouritesAt = favourites.UpdatedAt };
		}

		return merged;
	}

	/// <summary>
	/// Tells whether the profile's moment is newer than the stored one.
	/// </summary>
	/// <param name="stored">The stored moment, or <see langword="null"/> when the part is not set.</param>
	/// <param name="candidate">The moment in the profile.</param>
	/// <returns><see langword="true"/> when nothing is stored or the candidate is later.</returns>
	private static bool IsNewer(DateTimeOffset? stored, DateTimeOffset candidate)
	{
		return stored is null || stored < candidate;
	}

	/// <summary>
	/// Chooses the condition that fits a row: create when there is none, replace its revision otherwise.
	/// </summary>
	/// <param name="row">The stored row, or <see langword="null"/>.</param>
	/// <returns>The condition.</returns>
	private static ResourceWriteCondition ConditionOf(EncryptedAccountResource? row)
	{
		return row is null ? ResourceWriteCondition.CreateOnly : ResourceWriteCondition.ForRevision(row.Revision);
	}

	/// <summary>
	/// Writes the log line of a profile that cannot be split because it cannot be read, with the error code and nothing of the document.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="errorCode">The code of the error.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A profile cannot be read, so it is marked as moved without rows and its payload is emptied: {ErrorCode}")]
	private static partial void LogUnreadable(ILogger logger, string errorCode);

	/// <summary>
	/// Writes the log line of a profile that decrypts but is not a document this release reads; it is kept as it is.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="errorCode">The code of the error.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A profile decrypts but is not a document this release reads, so it is kept as it is: {ErrorCode}")]
	private static partial void LogUnsupported(ILogger logger, string errorCode);

	/// <summary>
	/// Writes the log line of a profile whose vehicle is newer than the vehicle row, which it replaces.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The vehicle of a profile is newer than the vehicle row, so it replaces the row")]
	private static partial void LogNewerVehicle(ILogger logger);
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : What reading a profile payload gave: the document, or nothing when the payload is damaged for good (a
	///              <see cref="Result"/> cannot carry <see langword="null"/>).
	/// </summary>
	/// <param name="Document">The document; <see langword="null"/> when the payload cannot be read.</param>
	private sealed record ReadOutcome(ProfileDocument? Document);
	#endregion
}
