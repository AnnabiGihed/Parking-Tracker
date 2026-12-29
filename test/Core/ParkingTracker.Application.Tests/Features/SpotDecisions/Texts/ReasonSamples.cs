using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.StreetSides;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Application.Tests.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One typical reason for every <see cref="ReasonCode"/>, with the arguments the Domain passes it, so that the text tests can
///              write every sentence in every language. A code without a sample fails the tests that use it.
/// </summary>
internal static class ReasonSamples
{
	#region Static Instances
	/// <summary>
	/// A street with a French and a Dutch name.
	/// </summary>
	internal static readonly ReasonArgument Street = ReasonArgument.Name("Rue Test", "Teststraat");

	/// <summary>
	/// A parking rule paid Monday to Saturday from 09:00 to 21:00.
	/// </summary>
	internal static readonly ParkingRule Rule = new(
		ZoneType.Payable,
		null,
		new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday },
		"09:00:00",
		"21:00:00",
		false,
		3.60m,
		20,
		270,
		47.00m);

	/// <summary>
	/// The rules of a street: the card's own sector and a tolerance agreement.
	/// </summary>
	private static readonly ReasonArgument Rules = ReasonArgument.Rules(
	[
		new RuleLine(null, SideRuleKind.Ranges, "1-9", SideRuleKind.None, string.Empty),
		new RuleLine("Ixelles", SideRuleKind.All, string.Empty, SideRuleKind.Ranges, "59 à fin"),
	]);
	#endregion

	#region Internal Methods
	/// <summary>
	/// Builds the sample reason of a code.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <returns>The reason.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The code has no sample.</exception>
	internal static DecisionReason For(ReasonCode code)
	{
		return code switch
		{
			ReasonCode.GpsNotPrecise => Of(code, ReasonArgument.Metres(26), ReasonArgument.Metres(25)),
			ReasonCode.AddressesUnreachable => Of(code, Rules),
			ReasonCode.FreeZone or ReasonCode.EventZone or ReasonCode.WholeStreet => Of(code, Street),
			ReasonCode.PayZone or ReasonCode.ZoneRulesUnchecked => Of(code, Street, ReasonArgument.Colour(1)),
			ReasonCode.ReservedZone => Of(code, Street, ReasonArgument.Raw("Car-sharing")),
			ReasonCode.Then => Of(code, Nested(ReasonCode.PayHint), Nested(ReasonCode.DiscHint)),
			ReasonCode.PlaceWithReason or ReasonCode.NotCoveredByScope => Of(code, Street, Nested(ReasonCode.OutsideAreas)),
			ReasonCode.BorderZone or ReasonCode.InArea or ReasonCode.AtAreaLimit => Of(code, ReasonArgument.Name("Secteur A1")),
			ReasonCode.OtherMunicipality => Of(code, ReasonArgument.Name("Uccle", "Ukkel"), ReasonArgument.Name("Etterbeek")),
			ReasonCode.WholeMunicipality or ReasonCode.BlueZonesOfMunicipality => Of(code, ReasonArgument.Name("Anderlecht", "Anderlecht")),
			ReasonCode.SavedDataUnreadable or ReasonCode.OfficialListChangedOn => Of(code, ReasonArgument.Raw("Check the note.")),
			ReasonCode.MunicipalityNote => Of(code, ReasonArgument.Raw("Uccle")),
			ReasonCode.NotInSector or ReasonCode.NotInSectorTolerance => Of(code, Street, ReasonArgument.Name("Ixelles", "Elsene"), ReasonArgument.Raw("Louise")),
			ReasonCode.StreetCondition => Of(code, Street, ReasonArgument.Raw("côté parc")),
			ReasonCode.PartOfStreet => Of(code, Street, Rules),
			ReasonCode.InFrontCondition or ReasonCode.InFrontCoveredBy => Of(code, Street, ReasonArgument.Raw("12"), ReasonArgument.Raw("côté parc")),
			ReasonCode.InFrontNotCovered => Of(code, Street, ReasonArgument.Raw("12"), Rules),
			ReasonCode.InFrontCovered => Of(code, Street, ReasonArgument.Raw("12")),
			ReasonCode.AtLimit => Of(code, Street, ReasonArgument.HouseNumbers(["4", "6"]), ReasonArgument.HouseNumbers(["8"])),
			ReasonCode.ReservedSpace => Of(code, ReasonArgument.Reservation(1), Nested(ReasonCode.PayHint)),
			ReasonCode.TimeLimitedSpace => Of(code, ReasonArgument.Reservation(16)),
			ReasonCode.ReservedSpaceNearby => Of(code, ReasonArgument.Reservation(5), ReasonArgument.Metres(3)),
			ReasonCode.Roadworks => Of(code, ReasonArgument.Raw("Travaux"), Nested(ReasonCode.RoadworksPlace, ReasonArgument.Raw("Rue Test")), Nested(ReasonCode.RoadworksUntil, ReasonArgument.Date("2026-12-18"))),
			ReasonCode.RoadworksPlace => Of(code, ReasonArgument.Raw("Rue Test")),
			ReasonCode.RoadworksUntil or ReasonCode.CardNotValidYet or ReasonCode.CardExpired => Of(code, ReasonArgument.Date("2026-12-18")),
			ReasonCode.DuringPaidHours => Of(code, Nested(ReasonCode.PayHint)),
			ReasonCode.NoNeedToPay => Of(code, Nested(ReasonCode.PaidParking), ReasonArgument.Rule(Rule), Nested(ReasonCode.NotOnHolidays), Nested(ReasonCode.StartsAgain, ReasonArgument.Moment(new PaidMoment(3, DayOfWeek.Monday, "09:00")))),
			ReasonCode.StartsAgain => Of(code, ReasonArgument.Moment(new PaidMoment(3, DayOfWeek.Monday, "09:00"))),
			ReasonCode.SharedPaidUntil or ReasonCode.SharedAnswerNext => Of(code, ReasonArgument.Moment(new PaidMoment(0, DayOfWeek.Monday, "18:00"))),
			ReasonCode.SharedAnswer or ReasonCode.SharedRoadworks or ReasonCode.SharedReservedNearby or ReasonCode.SharedNotChecked => Of(code),
			_ when HasNoArguments(code) => Of(code),
			_ => throw new ArgumentOutOfRangeException(nameof(code), code, "The code has no sample."),
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a code is a fixed sentence.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <returns><see langword="true"/> for the codes without arguments.</returns>
	private static bool HasNoArguments(ReasonCode code)
	{
		return code is ReasonCode.NoCard or ReasonCode.Offline or ReasonCode.ConnectionLost or ReasonCode.OffStreet
			or ReasonCode.SourceUnreachable or ReasonCode.SectorMapUnreachable or ReasonCode.ReservedSpacesUnreachable
			or ReasonCode.RoadworksUnreachable or ReasonCode.PaidHoursUnreachable or ReasonCode.ReservedUseDefault
			or ReasonCode.PayHint or ReasonCode.DiscHint or ReasonCode.ChooseMailles or ReasonCode.UnknownMunicipalityRules
			or ReasonCode.OutsideAreas or ReasonCode.SectorListUnavailable or ReasonCode.TheParkingDisc or ReasonCode.PaidParking
			or ReasonCode.NotOnHolidays or ReasonCode.OfficialListChanged or ReasonCode.OfficialListUnverified or ReasonCode.NoCardYet
			or ReasonCode.NoPosition or ReasonCode.UnexpectedError or ReasonCode.RoadworksDefaultTitle or ReasonCode.EventDefaultTitle;
	}

	/// <summary>
	/// Creates a reason.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <param name="arguments">The arguments.</param>
	/// <returns>The reason.</returns>
	private static DecisionReason Of(ReasonCode code, params ReasonArgument[] arguments) => DecisionReason.Of(code, arguments);

	/// <summary>
	/// Creates a reason as the argument of another one.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <param name="arguments">The arguments.</param>
	/// <returns>The nested argument.</returns>
	private static ReasonArgument Nested(ReasonCode code, params ReasonArgument[] arguments) => ReasonArgument.Nested(DecisionReason.Of(code, arguments));
	#endregion
}
