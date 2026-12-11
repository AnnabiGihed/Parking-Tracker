using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangePlaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ChangePlacesCommand"/> (ADR-0043): splits the profile first when it still needs it, checks that the
///              revision the caller read is the stored one (an account without a row has revision 0), applies the one change on the
///              current document with <see cref="PlacesEditor"/>, so a write changes one item and never replaces the list, and stores
///              the result under the next revision. A stale revision and a save that loses a race are precondition failures.
/// </summary>
public sealed class ChangePlacesCommandHandler : ICommandHandler<ChangePlacesCommand, ChangePlacesResponse>
{
	#region Fields
	/// <summary>
	/// The places rows.
	/// </summary>
	private readonly ResourceStore<AccountPlaces> places;

	/// <summary>
	/// Splits the profile on first access.
	/// </summary>
	private readonly ProfileSplitter splitter;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangePlacesCommandHandler"/> class.
	/// </summary>
	/// <param name="places">The places rows.</param>
	/// <param name="splitter">Splits the profile on first access.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ChangePlacesCommandHandler(ResourceStore<AccountPlaces> places, ProfileSplitter splitter, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(places);
		ArgumentNullException.ThrowIfNull(splitter);
		ArgumentNullException.ThrowIfNull(clock);
		this.places = places;
		this.splitter = splitter;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ChangePlacesResponse>> Handle(ChangePlacesCommand request, CancellationToken cancellationToken)
	{
		var account = await places.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ChangePlacesResponse>(account.Error, account.ResultExceptionType);
		}

		var split = await splitter.SplitAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (split.IsFailure)
		{
			return Result.Failure<ChangePlacesResponse>(split.Error, split.ResultExceptionType);
		}

		var row = await places.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if ((row?.Revision ?? 0) != request.ExpectedRevision)
		{
			return Result.Failure<ChangePlacesResponse>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
		}

		var current = StoredPlaces.Empty;
		if (row is not null)
		{
			var opened = places.Open<StoredPlaces>(account.Value, row);
			if (opened.IsFailure)
			{
				return Result.Failure<ChangePlacesResponse>(opened.Error);
			}

			current = opened.Value;
		}

		var newId = Guid.NewGuid();
		var changed = PlacesEditor.Apply(current, request.Change, clock.GetUtcNow(), newId);
		if (changed.IsFailure)
		{
			return Result.Failure<ChangePlacesResponse>(changed.Error, changed.ResultExceptionType);
		}

		var staged = await places.StageWriteAsync(account.Value, row, ResourceWriteCondition.ForRevision(request.ExpectedRevision), EncryptedAccountResource.DocumentSchemaVersion, changed.Value, cancellationToken).ConfigureAwait(false);
		if (staged.IsFailure)
		{
			return Result.Failure<ChangePlacesResponse>(staged.Error, staged.ResultExceptionType);
		}

		var save = await places.SaveAsync(cancellationToken).ConfigureAwait(false);
		if (save.IsFailure)
		{
			return Result.Failure<ChangePlacesResponse>(save.Error, save.ResultExceptionType);
		}

		return new ChangePlacesResponse(staged.Value, request.Change is PlacesChange.AddFavourite ? newId : null);
	}
	#endregion
}
