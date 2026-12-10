using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;

namespace ParkingTracker.ShadowCompare.Features.Points;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One card the comparison asks with: its name, which the comparison rows keep, and the card itself, or no card.
/// </summary>
/// <param name="Name">The name written in the rows: <c>none</c>, <c>bruxelles:&lt;sector&gt;</c> or <c>ixelles</c>.</param>
/// <param name="Card">The card, or <see langword="null"/> for a driver without one.</param>
public sealed record ShadowCardChoice(string Name, ParkingCard? Card)
{
	#region Constants
	/// <summary>
	/// The name of the choice without a card.
	/// </summary>
	public const string NoCardName = "none";

	/// <summary>
	/// The sector a Bruxelles card names where the point has none: the pentagon.
	/// </summary>
	public const string DefaultSector = "pentagone";

	/// <summary>
	/// The Ixelles zone the Ixelles card holds.
	/// </summary>
	public const string IxellesMaille = "IXLR_Ouest";

	/// <summary>
	/// The days the card is valid before and after the day of the run.
	/// </summary>
	private const int ValidityDays = 180;
	#endregion

	#region Factory Methods
	/// <summary>
	/// Makes the three cards of a point: none, the Bruxelles card of its sector and an Ixelles card, each valid on the day of the run.
	/// </summary>
	/// <param name="point">The point.</param>
	/// <param name="today">The day of the run.</param>
	/// <returns>The three choices, in that order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="point"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<ShadowCardChoice> For(ShadowPoint point, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(point);
		var period = new CardPeriod(today.AddDays(-ValidityDays), today.AddDays(ValidityDays));
		var sector = string.IsNullOrWhiteSpace(point.Sector) ? DefaultSector : point.Sector;
		return
		[
			new ShadowCardChoice(NoCardName, null),
			new ShadowCardChoice($"bruxelles:{sector}", new ParkingCard("bruxelles", sector, period, [], [], [])),
			new ShadowCardChoice("ixelles", new ParkingCard("ixelles", null, period, [], [IxellesMaille], [])),
		];
	}
	#endregion
}
