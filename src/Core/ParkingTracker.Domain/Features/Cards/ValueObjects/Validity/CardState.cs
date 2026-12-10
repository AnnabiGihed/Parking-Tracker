using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Whether the user's residents' card can be used today, and when not, why, as a reason the Application layer writes in the language of the user.
/// </summary>
/// <param name="IsValid">Whether the card is set up and valid today.</param>
/// <param name="Reason">Why the card cannot be used; <see langword="null"/> when it is valid.</param>
public sealed record CardState(bool IsValid, DecisionReason? Reason)
{
	#region Factory Methods
	/// <summary>
	/// Checks a card against today's date, taken from the local clock of the <see cref="TimeProvider"/>.
	/// </summary>
	/// <param name="card">The card's validity dates, or <see langword="null"/> when no card is set up.</param>
	/// <param name="timeProvider">Clock that supplies today's date.</param>
	/// <returns>Invalid with a reason when there is no card, it is not valid yet or it has expired; otherwise valid.</returns>
	public static CardState Evaluate(CardPeriod? card, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);
		return Evaluate(card, DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime));
	}

	/// <summary>
	/// Checks a card against a given day.
	/// </summary>
	/// <param name="card">The card's validity dates, or <see langword="null"/> when no card is set up.</param>
	/// <param name="today">The local calendar day to check against.</param>
	/// <returns>Invalid with a reason when there is no card, it is not valid yet or it has expired; otherwise valid.</returns>
	public static CardState Evaluate(CardPeriod? card, DateOnly today)
	{
		if (card is null)
		{
			return new CardState(false, DecisionReason.Of(ReasonCode.NoCardYet));
		}

		if (card.ValidFrom is { } from && today < from)
		{
			return new CardState(false, DecisionReason.Of(ReasonCode.CardNotValidYet, ReasonArgument.Date(from)));
		}

		if (card.ValidTo is { } to && today > to)
		{
			return new CardState(false, DecisionReason.Of(ReasonCode.CardExpired, ReasonArgument.Date(to)));
		}

		return new CardState(true, null);
	}
	#endregion
}
