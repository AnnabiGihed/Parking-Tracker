using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Domain.Features.Cards.ValueObjects.Scopes;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Whether the card covers a place, for zones that accept residents' cards, with the reason as a code.
/// </summary>
/// <param name="State">Whether the saved card applies at the place.</param>
/// <param name="Why">The reason, which the caller puts in a sentence; <see langword="null"/> for <see cref="CardScopeState.Streets"/>.</param>
public sealed record CardScope(CardScopeState State, DecisionReason? Why)
{
	#region Factory Methods
	/// <summary>
	/// Creates the answer "the card covers this place".
	/// </summary>
	/// <param name="why">Reason for the user.</param>
	/// <returns>Scope stating that the card applies.</returns>
	public static CardScope Yes(DecisionReason why) => new(CardScopeState.Yes, why);

	/// <summary>
	/// Creates the answer "the card does not cover this place".
	/// </summary>
	/// <param name="why">Reason for the user.</param>
	/// <returns>Scope stating that the card does not apply.</returns>
	public static CardScope No(DecisionReason why) => new(CardScopeState.No, why);

	/// <summary>
	/// Creates the answer "the user has to check".
	/// </summary>
	/// <param name="why">Reason for the user.</param>
	/// <returns>Scope asking the user to check the card conditions.</returns>
	public static CardScope Check(DecisionReason why) => new(CardScopeState.Check, why);

	/// <summary>
	/// Creates the answer "decide with the City street lists".
	/// </summary>
	/// <returns>Scope that defers to the street list of the sector.</returns>
	public static CardScope Streets() => new(CardScopeState.Streets, null);
	#endregion
}
