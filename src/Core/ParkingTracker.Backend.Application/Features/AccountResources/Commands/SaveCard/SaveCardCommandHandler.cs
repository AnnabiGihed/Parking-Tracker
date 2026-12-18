using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveCard;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SaveCardCommand"/> (ADR-0043): stores the card with the moment of the write under the revision the row will
///              have. The write must be based on what is stored: a create over an existing card and a replacement at another revision
///              are precondition failures, and so is a save that loses a race.
/// </summary>
public sealed class SaveCardCommandHandler : ICommandHandler<SaveCardCommand, ResourceRevision>
{
	#region Fields
	/// <summary>
	/// The card rows.
	/// </summary>
	private readonly ResourceStore<AccountCard> cards;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveCardCommandHandler"/> class.
	/// </summary>
	/// <param name="cards">The card rows.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SaveCardCommandHandler(ResourceStore<AccountCard> cards, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(cards);
		ArgumentNullException.ThrowIfNull(clock);
		this.cards = cards;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRevision>> Handle(SaveCardCommand request, CancellationToken cancellationToken)
	{
		var account = await cards.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRevision>(account.Error, account.ResultExceptionType);
		}

		var existing = await cards.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		var stored = new StoredCard(request.Card, clock.GetUtcNow());
		var staged = await cards.StageWriteAsync(account.Value, existing, request.Condition, EncryptedAccountResource.DocumentSchemaVersion, stored, cancellationToken).ConfigureAwait(false);
		if (staged.IsFailure)
		{
			return Result.Failure<ResourceRevision>(staged.Error, staged.ResultExceptionType);
		}

		var save = await cards.SaveAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<ResourceRevision>(save.Error, save.ResultExceptionType) : new ResourceRevision(staged.Value);
	}
	#endregion
}
