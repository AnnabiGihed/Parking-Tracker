using ParkingTracker.Domain.Features.Cards.Services;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Scopes;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.StreetSides;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.Services.Text;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Services;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Texts;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.Services;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Decides whether the user's card covers a spot: the card, the zone rule, the card's scope and, for the City of
///              Brussels, the street lists and house numbers. The decision is a chain of <see cref="DecisionStep"/> values:
///              each asks for the live data it needs and continues with the outcome, so no input or output happens here.
///              A source that fails gives the answer "can't verify" with the reason, never a guess. Reserved spaces, roadworks and
///              paid hours are added by <see cref="SpotAnnotator"/> once the zone decision is made.
/// </summary>
public static class SpotDecider
{
	#region Constants
	/// <summary>
	/// The worst GPS accuracy, in metres, for which an answer is given.
	/// </summary>
	public const double MaxGpsAccuracyMetres = 25;

	/// <summary>
	/// How far from a street surface, in metres, a place is still taken to be on it (before adding the GPS accuracy).
	/// </summary>
	public const double ZoneSnapMetres = 8;

	/// <summary>
	/// The most the GPS accuracy adds to <see cref="ZoneSnapMetres"/>, in metres.
	/// </summary>
	public const double ZoneSnapAccuracyCapMetres = 15;

	/// <summary>
	/// How far from the place, in degrees of latitude, the street surfaces are fetched (before padding).
	/// </summary>
	public const double ZoneBoxDelta = 0.0007;

	/// <summary>
	/// The most house numbers named in an answer for one side of a limit.
	/// </summary>
	private const int MaxListedNumbers = 4;
	#endregion

	#region Public Methods
	/// <summary>
	/// Starts the decision.
	/// </summary>
	/// <param name="question">The card, the place and the moment.</param>
	/// <returns>The first step: an answer for a card, connection or GPS problem, otherwise the request for the street surfaces.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="question"/> is <see langword="null"/>.</exception>
	public static DecisionStep Begin(SpotQuestion question)
	{
		ArgumentNullException.ThrowIfNull(question);
		var early = CheckPreconditions(question);
		if (early is not null)
		{
			return new DecisionStep.Decided(early);
		}

		var box = GeoBox.Around(question.Point, ZoneBoxDelta);
		return new DecisionStep.NeedZones(box.Pad(), zones => OnZones(question, box, zones));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks what must hold before any data is fetched: a card, a valid card period, a connection and a precise enough fix.
	/// </summary>
	/// <param name="question">The question being decided.</param>
	/// <returns>The decision when a precondition fails, otherwise <see langword="null"/>.</returns>
	private static SpotDecision? CheckPreconditions(SpotQuestion question)
	{
		var context = question.Context;
		if (context.Card is null)
		{
			return SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.NoCard));
		}

		var cardState = CardState.Evaluate(context.Card.Period, DateOnly.FromDateTime(question.Now.DateTime));
		if (!cardState.IsValid)
		{
			return SpotDecision.Create(Verdict.Pay, cardState.Reason ?? DecisionReason.Of(ReasonCode.NoCardYet));
		}

		if (!question.IsOnline)
		{
			return SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline));
		}

		return question.AccuracyMetres is { } accuracy && accuracy > MaxGpsAccuracyMetres
			? SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.GpsNotPrecise, ReasonArgument.Metres(JsText.Round(accuracy)), ReasonArgument.Metres((long)MaxGpsAccuracyMetres)))
			: null;
	}

	/// <summary>
	/// Continues the decision once the zones are known.
	/// </summary>
	/// <param name="question">The question being decided.</param>
	/// <param name="box">The bounding box.</param>
	/// <param name="zones">The zone surfaces.</param>
	/// <returns>The next step.</returns>
	private static DecisionStep OnZones(SpotQuestion question, GeoBox box, Result<IReadOnlyList<ZoneSurface>> zones)
	{
		if (zones.IsFailure)
		{
			return Annotate(question, SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SourceUnreachable)));
		}

		var accuracy = question.AccuracyMetres ?? 0;
		var (nearest, metres) = NearestSurface(zones.Value, question.Point);
		if (nearest is null || metres > ZoneSnapMetres + Math.Min(accuracy, ZoneSnapAccuracyCapMetres))
		{
			return Annotate(question, SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		}

		var code = nearest.ZoneCode;
		return !string.IsNullOrEmpty(code) && nearest.ColourCode != 0
			? new DecisionStep.NeedRule(code, rules => OnRule(question, box, zones.Value, nearest, code, rules))
			: DecideZone(question, box, zones.Value, new ZoneReading(nearest, null, null));
	}

	/// <summary>
	/// Finds the zone surface nearest to the point.
	/// </summary>
	/// <param name="zones">The zone surfaces.</param>
	/// <param name="point">Position the question is about.</param>
	/// <returns>The nearest surface, or <see langword="null"/> when there is none, with its distance in metres.</returns>
	private static (ZoneSurface? Surface, double Metres) NearestSurface(IReadOnlyList<ZoneSurface> zones, GeoPoint point)
	{
		ZoneSurface? nearest = null;
		var nearestMetres = double.PositiveInfinity;
		foreach (var zone in zones)
		{
			var distance = zone.Shape.ClosestTo(point).Metres;
			if (distance < nearestMetres)
			{
				nearestMetres = distance;
				nearest = zone;
			}
		}

		return (nearest, nearestMetres);
	}

	/// <summary>
	/// Continues the decision once the rule of the zone is known.
	/// </summary>
	/// <param name="question">The question being decided.</param>
	/// <param name="box">The bounding box.</param>
	/// <param name="zones">The zone surfaces.</param>
	/// <param name="surface">Zone surface of the street.</param>
	/// <param name="code">Zone code to look up.</param>
	/// <param name="rules">Parking rules by zone code, or the failure.</param>
	/// <returns>The next step.</returns>
	private static DecisionStep OnRule(SpotQuestion question, GeoBox box, IReadOnlyList<ZoneSurface> zones, ZoneSurface surface, string code, Result<IReadOnlyDictionary<string, ParkingRule>> rules)
	{
		var reading = rules.IsFailure
			? new ZoneReading(surface, null, rules.Error.Message)
			: new ZoneReading(surface, rules.Value.GetValueOrDefault(code), null);
		return DecideZone(question, box, zones, reading);
	}

	/// <summary>
	/// Decides for a zone once its rule, if any, is read.
	/// </summary>
	/// <param name="question">The question being decided.</param>
	/// <param name="box">The bounding box.</param>
	/// <param name="zones">The zone surfaces.</param>
	/// <param name="reading">Zone surface, its parking rule and any rule error.</param>
	/// <returns>The next step.</returns>
	private static DecisionStep DecideZone(SpotQuestion question, GeoBox box, IReadOnlyList<ZoneSurface> zones, ZoneReading reading)
	{
		var surface = reading.Surface;
		var type = ZoneClassifier.Classify(surface.ColourCode, reading.Rule);
		var early = DecideByZoneType(surface, reading, type);
		if (early is not null)
		{
			return Annotate(question, early);
		}

		var context = question.Context;
		if (!AreaDecider.NeedsMailles(context))
		{
			return DecideScope(new ZoneCase(question, zones, reading, type), box, []);
		}

		return new DecisionStep.NeedMailles(box.Pad(), mailles => mailles.IsFailure
			? Annotate(question, SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SectorMapUnreachable), reading))
			: DecideScope(new ZoneCase(question, zones, reading, type), box, mailles.Value));
	}

	/// <summary>
	/// Decides from the type of the zone when the type alone settles the answer.
	/// </summary>
	/// <param name="surface">Zone surface of the street.</param>
	/// <param name="reading">Zone surface, its parking rule and any rule error.</param>
	/// <param name="type">Type of the zone, if recognised.</param>
	/// <returns>The decision, or <see langword="null"/> when more data is needed.</returns>
	private static SpotDecision? DecideByZoneType(ZoneSurface surface, ZoneReading reading, ZoneType? type)
	{
		var where = WhereOf(surface);
		var colour = ReasonArgument.Colour(surface.ColourCode);
		if (type == ZoneType.Free)
		{
			return SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.FreeZone, where), reading);
		}

		if (ZoneClassifier.IsEvent(surface.ColourCode, reading.Rule))
		{
			return SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.EventZone, where), reading);
		}

		return type switch
		{
			ZoneType.Payable => SpotDecision.Create(Verdict.Pay, Then(DecisionReason.Of(ReasonCode.PayZone, where, colour), ReasonCode.PayHint), reading),
			ZoneType.Reserved => SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.ReservedZone, where, ReservedName(reading.Rule)), reading),
			null => SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.ZoneRulesUnchecked, where, colour), reading),
			_ => null,
		};
	}

	/// <summary>
	/// Builds the decision for a zone type that the card does not cover.
	/// </summary>
	/// <param name="type">Type of the zone, if recognised.</param>
	/// <param name="reading">Zone surface, its parking rule and any rule error.</param>
	/// <param name="reason">Why the card does not cover the place.</param>
	/// <returns>Decision stating that the card does not cover the zone.</returns>
	private static SpotDecision NotCovered(ZoneType? type, ZoneReading reading, DecisionReason reason)
	{
		return type == ZoneType.Disk
			? SpotDecision.Create(Verdict.ParkingDisc, Then(reason, ReasonCode.DiscHint), reading)
			: SpotDecision.Create(Verdict.Pay, Then(reason, ReasonCode.PayHint), reading);
	}

	/// <summary>
	/// Puts a hint after a reason.
	/// </summary>
	/// <param name="reason">The reason.</param>
	/// <param name="hint">The code of the hint, which has no argument.</param>
	/// <returns>The two reasons one after the other.</returns>
	private static DecisionReason Then(DecisionReason reason, ReasonCode hint)
	{
		return DecisionReason.Of(ReasonCode.Then, ReasonArgument.Nested(reason), ReasonArgument.Nested(DecisionReason.Of(hint)));
	}

	/// <summary>
	/// Names a street surface in both languages.
	/// </summary>
	/// <param name="surface">The zone surface.</param>
	/// <returns>The name argument.</returns>
	private static ReasonArgument WhereOf(ZoneSurface surface) => ReasonArgument.Name(surface.FrenchName, surface.DutchName);

	/// <summary>
	/// Names the reserved use of a rule for a message.
	/// </summary>
	/// <param name="rule">The parking rule.</param>
	/// <returns>The name of the reserved use, or the words for a use that has no name.</returns>
	private static ReasonArgument ReservedName(ParkingRule? rule)
	{
		return string.IsNullOrEmpty(rule?.Name)
			? ReasonArgument.Nested(DecisionReason.Of(ReasonCode.ReservedUseDefault))
			: ReasonArgument.Raw(rule.Name);
	}

	/// <summary>
	/// Decides whether the card covers the area of the zone.
	/// </summary>
	/// <param name="zoneCase">Zone being decided, with its question, reading and type.</param>
	/// <param name="box">The bounding box.</param>
	/// <param name="mailles">Sector mailles (grid cells) that cover the searched area.</param>
	/// <returns>The next step.</returns>
	private static DecisionStep DecideScope(ZoneCase zoneCase, GeoBox box, IReadOnlyList<SectorMaille> mailles)
	{
		var question = zoneCase.Question;
		var surface = zoneCase.Reading.Surface;
		var where = WhereOf(surface);
		var scope = CardScopeEvaluator.Evaluate(question.Context, surface, question.Point, mailles, question.AccuracyMetres ?? 0);
		var why = scope.Why is { } scopeReason ? ReasonArgument.Nested(scopeReason) : null;
		return scope.State switch
		{
			CardScopeState.Yes => Annotate(question, SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.PlaceWithReason, where, why!), zoneCase.Reading)),
			CardScopeState.No => Annotate(question, NotCovered(zoneCase.Type, zoneCase.Reading, DecisionReason.Of(ReasonCode.NotCoveredByScope, where, why!))),
			CardScopeState.Check => Annotate(question, SpotDecision.Create(Verdict.CheckCard, DecisionReason.Of(ReasonCode.PlaceWithReason, where, why!), zoneCase.Reading)),
			_ => DecideStreetList(zoneCase, box),
		};
	}

	/// <summary>
	/// Decides from the street list of the official sector.
	/// </summary>
	/// <param name="zoneCase">Zone being decided, with its question, reading and type.</param>
	/// <param name="box">The bounding box.</param>
	/// <returns>The next step.</returns>
	private static DecisionStep DecideStreetList(ZoneCase zoneCase, GeoBox box)
	{
		var question = zoneCase.Question;
		var reading = zoneCase.Reading;
		var context = question.Context;
		var surface = reading.Surface;
		var where = WhereOf(surface);
		if (context.Sector is null)
		{
			return Annotate(question, SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SectorListUnavailable), reading));
		}

		var street = context.Sector.FindStreet(surface.FrenchName, surface.DutchName);
		IReadOnlyList<RuleSet> sets = street is null ? [] : street.RuleSetsFor(surface.Municipality, context.Tolerances);
		if (sets.Count == 0)
		{
			var code = HasToleranceHint(street, surface) ? ReasonCode.NotInSectorTolerance : ReasonCode.NotInSector;
			return Annotate(question, NotCovered(zoneCase.Type, reading, DecisionReason.Of(code, where, ReasonArgument.Name(NameNormalizer.TitleCase(surface.Municipality)), ReasonArgument.Raw(context.Sector.Definition.Name))));
		}

		if (context.ListProblem is { } problem)
		{
			return Annotate(question, SpotDecision.CantVerify(problem, reading));
		}

		var rules = ReasonArgument.Rules(sets.Select(set => new RuleLine(set.Label, set.Odd.Kind, set.Odd.Text, set.Even.Kind, set.Even.Text)));
		if (sets.Any(set => set.Odd.IsAll && set.Even.IsAll))
		{
			return Annotate(question, SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.WholeStreet, where), reading));
		}

		if (RuleSet.FindCondition(sets, StreetSide.Odd) is not null && RuleSet.FindCondition(sets, StreetSide.Even) is { } condition)
		{
			return Annotate(question, SpotDecision.Create(Verdict.CheckSigns, DecisionReason.Of(ReasonCode.StreetCondition, where, ReasonArgument.Raw(condition.Text)), reading));
		}

		var match = new StreetMatch(street!, sets, rules);
		return new DecisionStep.NeedAddresses(box, points => points.IsFailure
			? Annotate(question, SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.AddressesUnreachable, rules), reading))
			: Annotate(question, DecideByHouseNumber(zoneCase, match, points.Value)));
	}

	/// <summary>
	/// Tells whether the street has a tolerance agreement for the municipality of the surface, which the card lacks.
	/// </summary>
	/// <param name="street">Matching street rules, if any.</param>
	/// <param name="surface">Zone surface of the street.</param>
	/// <returns><see langword="true"/> when an agreement of the municipality lists the street.</returns>
	private static bool HasToleranceHint(StreetRules? street, ZoneSurface surface)
	{
		var commune = NameNormalizer.Normalize(surface.Municipality);
		return street is not null && street.Tolerances.Any(t => string.Equals(NameNormalizer.Normalize(t.Commune), commune, StringComparison.Ordinal));
	}

	/// <summary>
	/// Decides from the house numbers of the street list.
	/// </summary>
	/// <param name="zoneCase">Zone being decided, with its question, reading and type.</param>
	/// <param name="match">Street found in the sector list.</param>
	/// <param name="points">Address points near the place.</param>
	/// <returns>Decision for the house number nearest to the place.</returns>
	private static SpotDecision DecideByHouseNumber(ZoneCase zoneCase, StreetMatch match, IReadOnlyList<AddressPoint> points)
	{
		var question = zoneCase.Question;
		var reading = zoneCase.Reading;
		var surface = reading.Surface;
		var commune = NameNormalizer.Normalize(surface.Municipality);
		var mine = AddressAssigner.Assign(points, zoneCase.Zones, question.Context.Sector)
			.Where(a => a.StreetIndex == match.Street.Index && string.Equals(a.Commune, commune, StringComparison.Ordinal))
			.ToList();
		var (best, bestMetres) = NearestAddress(mine, question.Point);
		if (best is null)
		{
			return SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.PartOfStreet, WhereOf(surface), match.Rules), reading);
		}

		var street = ReasonArgument.Name(match.Street.FrenchName, match.Street.DutchName);
		var number = ReasonArgument.Raw(best.Text);
		var condition = RuleSet.FindCondition(match.Sets, best.House.Side);
		if (condition is not null && RuleSet.FindCovering(match.Sets, best.House) is null)
		{
			return SpotDecision.Create(Verdict.CheckSigns, DecisionReason.Of(ReasonCode.InFrontCondition, street, number, ReasonArgument.Raw(condition.Text)), reading);
		}

		var limit = LimitBetweenNumbers(zoneCase, match, mine, bestMetres);
		if (limit is not null)
		{
			return limit;
		}

		var covering = RuleSet.FindCovering(match.Sets, best.House);
		if (covering is null)
		{
			return NotCovered(zoneCase.Type, reading, DecisionReason.Of(ReasonCode.InFrontNotCovered, street, number, match.Rules));
		}

		var covered = covering.Label is null
			? DecisionReason.Of(ReasonCode.InFrontCovered, street, number)
			: DecisionReason.Of(ReasonCode.InFrontCoveredBy, street, number, ReasonArgument.Raw(covering.Label));
		return SpotDecision.Create(Verdict.Free, covered, reading);
	}

	/// <summary>
	/// Looks for a limit that applies between the two nearest numbers.
	/// </summary>
	/// <param name="zoneCase">Zone being decided, with its question, reading and type.</param>
	/// <param name="match">Street found in the sector list.</param>
	/// <param name="mine">Addresses assigned to the matched street.</param>
	/// <param name="bestMetres">Distance in metres to the nearest address.</param>
	/// <returns>The decision, or <see langword="null"/> when no limit applies.</returns>
	private static SpotDecision? LimitBetweenNumbers(ZoneCase zoneCase, StreetMatch match, IReadOnlyList<AssignedAddress> mine, double bestMetres)
	{
		var question = zoneCase.Question;
		var margin = Math.Max(CardScopeEvaluator.BorderMarginMetres, question.AccuracyMetres ?? 0);
		var close = mine.Where(a => GeoMath.Distance(question.Point, a.Position) <= bestMetres + margin).ToList();
		var covered = close.Where(a => RuleSet.FindCovering(match.Sets, a.House) is not null).ToList();
		var notCovered = close.Where(a => RuleSet.FindCovering(match.Sets, a.House) is null).ToList();
		return covered.Count > 0 && notCovered.Count > 0
			? SpotDecision.Create(
				Verdict.CheckNumber,
				DecisionReason.Of(ReasonCode.AtLimit, WhereOf(zoneCase.Reading.Surface), NumberList(covered), NumberList(notCovered)),
				zoneCase.Reading)
			: null;
	}

	/// <summary>
	/// Finds the assigned address nearest to the point.
	/// </summary>
	/// <param name="addresses">Address points assigned to the surface.</param>
	/// <param name="point">Position the question is about.</param>
	/// <returns>The nearest address, or <see langword="null"/> when there is none, with its distance in metres.</returns>
	private static (AssignedAddress? Address, double Metres) NearestAddress(IReadOnlyList<AssignedAddress> addresses, GeoPoint point)
	{
		AssignedAddress? nearest = null;
		var nearestMetres = double.PositiveInfinity;
		foreach (var address in addresses)
		{
			var distance = GeoMath.Distance(point, address.Position);
			if (distance < nearestMetres)
			{
				nearestMetres = distance;
				nearest = address;
			}
		}

		return (nearest, nearestMetres);
	}

	/// <summary>
	/// Lists the house numbers of some addresses, the first four without repeats.
	/// </summary>
	/// <param name="addresses">Address points assigned to the surface.</param>
	/// <returns>The numbers as an argument.</returns>
	private static ReasonArgument NumberList(IEnumerable<AssignedAddress> addresses)
	{
		return ReasonArgument.HouseNumbers(addresses.Select(a => a.Text).Distinct(StringComparer.Ordinal).Take(MaxListedNumbers));
	}

	/// <summary>
	/// Adds the notes about works and reserved spaces to a decision.
	/// </summary>
	/// <param name="question">The question being decided.</param>
	/// <param name="decision">The decision so far.</param>
	/// <returns>The next step.</returns>
	private static DecisionStep Annotate(SpotQuestion question, SpotDecision decision) => SpotAnnotator.Begin(question, decision);
	#endregion
}
