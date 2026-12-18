using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetCard;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetCardQuery"/> (ADR-0043): reads and decrypts the card. An account that no longer exists is an authentication failure, so the old access
///              token of an erased account stops working; an account without a card is a not-found; a card that cannot be read is a failure
///              that tells the caller nothing of the cause.
/// </summary>
public sealed class GetCardQueryHandler : IQueryHandler<GetCardQuery, ResourceRead<CardDocument>>
{
	#region Fields
	/// <summary>
	/// The card rows.
	/// </summary>
	private readonly ResourceStore<AccountCard> cards;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetCardQueryHandler"/> class.
	/// </summary>
	/// <param name="cards">The card rows.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetCardQueryHandler(ResourceStore<AccountCard> cards)
	{
		ArgumentNullException.ThrowIfNull(cards);
		this.cards = cards;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRead<CardDocument>>> Handle(GetCardQuery request, CancellationToken cancellationToken)
	{
		var account = await cards.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRead<CardDocument>>(account.Error, account.ResultExceptionType);
		}

		var row = await cards.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			return Result.Failure<ResourceRead<CardDocument>>(AccountResourceErrors.NotFound, ResultExceptionType.NotFound);
		}

		var opened = cards.Open<StoredCard>(account.Value, row);
		return opened.IsFailure
			? Result.Failure<ResourceRead<CardDocument>>(opened.Error)
			: new ResourceRead<CardDocument>(opened.Value.Card, row.Revision);
	}
	#endregion
}
