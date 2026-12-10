using ParkingTracker.Domain.Features.Cards.ValueObjects.Scopes;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Shared.Services.Text;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.Services;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Domain.Features.Cards.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Decides whether the user's card covers a place in a zone that accepts residents' cards, by the kind of the
///              card's municipality: street lists, areas (mailles), the whole municipality, blue zones only, or unknown.
/// </summary>
public static class CardScopeEvaluator
{
	#region Constants
	/// <summary>
	/// How close to an area of the card, in metres, a place still counts as at its limit.
	/// </summary>
	public const double BorderMarginMetres = 12;

	/// <summary>
	/// The colour code of the blue zones.
	/// </summary>
	private const int BlueColour = 5;
	#endregion

	#region Public Methods
	/// <summary>
	/// Decides whether the card covers a place.
	/// </summary>
	/// <param name="context">The card and its municipality.</param>
	/// <param name="zone">The street surface at the place.</param>
	/// <param name="point">Position the question is about.</param>
	/// <param name="mailles">The sector areas published around the place; empty when none were fetched.</param>
	/// <param name="accuracyMetres">The GPS accuracy, which widens the margin at an area's limit; 0 when unknown.</param>
	/// <returns>The scope, with the reason when it is not the street lists.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static CardScope Evaluate(DecisionContext context, ZoneSurface zone, GeoPoint point, IReadOnlyList<SectorMaille> mailles, double accuracyMetres = 0)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(zone);
		ArgumentNullException.ThrowIfNull(mailles);
		var municipality = context.Municipality;
		var border = mailles.FirstOrDefault(m => context.Lims.Contains(m.ZoneCode) && m.Shape.ClosestTo(point).Metres == 0);
		if (border is not null)
		{
			return CardScope.Yes(DecisionReason.Of(ReasonCode.BorderZone, ReasonArgument.Name(border.DisplayName)));
		}

		if (!string.Equals(NameNormalizer.Normalize(zone.Municipality), NameNormalizer.Normalize(municipality.Mu), StringComparison.Ordinal))
		{
			return municipality.Kind == MunicipalityKind.Streets
				? CardScope.Streets()
				: CardScope.No(DecisionReason.Of(ReasonCode.OtherMunicipality, ReasonArgument.Name(NameNormalizer.TitleCase(zone.Municipality)), MunicipalityName(municipality)));
		}

		return municipality.Kind switch
		{
			MunicipalityKind.Streets => CardScope.Streets(),
			MunicipalityKind.Whole => CardScope.Yes(DecisionReason.Of(ReasonCode.WholeMunicipality, MunicipalityName(municipality))),
			MunicipalityKind.Wsl => IsBlue(zone)
				? CardScope.Yes(DecisionReason.Of(ReasonCode.BlueZonesOfMunicipality, MunicipalityName(municipality)))
				: CardScope.Check(NoteOf(municipality)),
			MunicipalityKind.Unknown => CardScope.Check(NoteOf(municipality)),
			MunicipalityKind.Mailles => EvaluateMailles(context, point, mailles, accuracyMetres),
			_ => CardScope.Check(DecisionReason.Of(ReasonCode.UnknownMunicipalityRules)),
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Names the municipality of the card in both languages.
	/// </summary>
	/// <param name="municipality">The municipality of the card.</param>
	/// <returns>The name argument.</returns>
	private static ReasonArgument MunicipalityName(Municipality municipality) => ReasonArgument.Name(municipality.Name, municipality.NameNl);

	/// <summary>
	/// Builds the reason of a municipality whose card cannot be checked automatically: its note, given by its key.
	/// </summary>
	/// <param name="municipality">The municipality of the card.</param>
	/// <returns>The note as a reason.</returns>
	private static DecisionReason NoteOf(Municipality municipality)
	{
		return DecisionReason.Of(ReasonCode.MunicipalityNote, ReasonArgument.Raw(municipality.NoteKey ?? string.Empty));
	}

	/// <summary>
	/// Determines whether the zone is a blue (residents) zone.
	/// </summary>
	/// <param name="zone">Zone surface to test.</param>
	/// <returns><see langword="true"/> when the zone is a blue (residents) zone; otherwise <see langword="false"/>.</returns>
	private static bool IsBlue(ZoneSurface zone)
	{
		return ZoneClassifier.Classify(zone.ColourCode, null) == ZoneType.Disk || zone.ColourCode == BlueColour;
	}

	/// <summary>
	/// Evaluates the card scope against the sector mailles around the point.
	/// </summary>
	/// <param name="context">The decision context.</param>
	/// <param name="point">Position the question is about.</param>
	/// <param name="mailles">Sector mailles (grid cells) that cover the searched area.</param>
	/// <param name="accuracyMetres">GPS accuracy radius in metres.</param>
	/// <returns>The scope of the card at the point.</returns>
	private static CardScope EvaluateMailles(DecisionContext context, GeoPoint point, IReadOnlyList<SectorMaille> mailles, double accuracyMetres)
	{
		if (context.Mailles.Count == 0)
		{
			return CardScope.Check(DecisionReason.Of(ReasonCode.ChooseMailles));
		}

		var mine = mailles.Where(m => context.Mailles.Contains(m.ZoneCode)).ToList();
		var hit = mine.FirstOrDefault(m => m.Shape.ClosestTo(point).Metres == 0);
		if (hit is not null)
		{
			return CardScope.Yes(DecisionReason.Of(ReasonCode.InArea, ReasonArgument.Name(hit.DisplayName)));
		}

		var nearest = mine.Select(m => (Maille: m, Metres: m.Shape.ClosestTo(point).Metres)).OrderBy(entry => entry.Metres).FirstOrDefault();
		return nearest.Maille is not null && nearest.Metres <= Math.Max(BorderMarginMetres, accuracyMetres)
			? CardScope.Check(DecisionReason.Of(ReasonCode.AtAreaLimit, ReasonArgument.Name(nearest.Maille.DisplayName)))
			: CardScope.No(DecisionReason.Of(ReasonCode.OutsideAreas));
	}
	#endregion
}
