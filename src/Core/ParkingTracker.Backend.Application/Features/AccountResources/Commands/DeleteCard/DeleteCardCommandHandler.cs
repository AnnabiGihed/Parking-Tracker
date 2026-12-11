using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteCard;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="DeleteCardCommand"/> (ADR-0043): splits the profile first when it still needs it, then deletes the card when it is at the revision the caller names.
///              An account without one is a not-found; a stale revision, and a save that loses a race, are precondition failures. The
///              row is deleted for good: nothing keeps a history.
/// </summary>
public sealed class DeleteCardCommandHandler : ICommandHandler<DeleteCardCommand>
{
	#region Fields
	/// <summary>
	/// The rows of the resource.
	/// </summary>
	private readonly ResourceStore<AccountCard> rows;

	/// <summary>
	/// Splits the profile on first access.
	/// </summary>
	private readonly ProfileSplitter splitter;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeleteCardCommandHandler"/> class.
	/// </summary>
	/// <param name="rows">The rows of the resource.</param>
	/// <param name="splitter">Splits the profile on first access.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DeleteCardCommandHandler(ResourceStore<AccountCard> rows, ProfileSplitter splitter)
	{
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(splitter);
		this.rows = rows;
		this.splitter = splitter;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(DeleteCardCommand request, CancellationToken cancellationToken)
	{
		var account = await rows.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure(account.Error, account.ResultExceptionType);
		}

		var split = await splitter.SplitAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (split.IsFailure)
		{
			return Result.Failure(split.Error, split.ResultExceptionType);
		}

		var existing = await rows.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		var staged = await rows.StageDeleteAsync(existing, request.ExpectedRevision, cancellationToken).ConfigureAwait(false);
		return staged.IsFailure ? staged : await rows.SaveAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
