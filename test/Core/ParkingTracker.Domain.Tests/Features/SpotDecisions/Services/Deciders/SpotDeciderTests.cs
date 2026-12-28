using ParkingTracker.Domain.Features.PaidHours.Services;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Services;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;
using ParkingTracker.Domain.Tests.Features.SpotDecisions.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.SpotDecisions.Services.Deciders;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="SpotDecider"/> and <see cref="SpotAnnotator"/>: the answers for a missing or expired
///              card, a poor fix, a failed source, each zone type and each municipality kind, reserved spaces, roadworks and
///              paid hours. The recorded real-world places are in the parity tests of the Infrastructure test project.
/// </summary>
public sealed class SpotDeciderTests
{
	#region Test Infrastructure
	/// <summary>
	/// A Sunday, when paid parking does not apply.
	/// </summary>
	private static readonly DateTimeOffset Sunday = new(2026, 11, 15, 11, 0, 0, TimeSpan.FromHours(1));

	/// <summary>
	/// The street of most tests, whose Dutch name is its French name.
	/// </summary>
	private static readonly ReasonArgument Street = ReasonArgument.Name("Rue Test");

	/// <summary>
	/// The municipality of the test cards in both languages.
	/// </summary>
	private static readonly ReasonArgument Testville = ReasonArgument.Name("Testville", "Teststad");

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

	/// <summary>
	/// Puts a hint after a reason.
	/// </summary>
	/// <param name="reason">The reason.</param>
	/// <param name="hint">The code of the hint.</param>
	/// <returns>The two reasons one after the other.</returns>
	private static DecisionReason Then(DecisionReason reason, ReasonCode hint) => Of(ReasonCode.Then, ReasonArgument.Nested(reason), Nested(hint));

	/// <summary>
	/// Runs the decider over the script and returns its decision.
	/// </summary>
	/// <param name="script">Script that answers the data requests of the decision.</param>
	/// <param name="question">The question being decided.</param>
	/// <returns>Decision.</returns>
	private static SpotDecision Decide(DecisionScript script, SpotQuestion question) => script.Run(SpotDecider.Begin(question));

	/// <summary>
	/// Creates a script that answers with the zone and, when given, its rule.
	/// </summary>
	/// <param name="surface">Zone surface the script answers with.</param>
	/// <param name="rule">The parking rule.</param>
	/// <returns>Decision script.</returns>
	private static DecisionScript ScriptFor(ZoneSurface surface, ParkingRule? rule = null)
	{
		var script = new DecisionScript
		{
			Zones = DecisionScript.Ok(surface),
			Spaces = Listed(Array.Empty<ReservedSpace>()),
			Works = Listed(Array.Empty<WorkItem>()),
		};
		if (rule is not null && surface.ZoneCode is not null)
		{
			script.Rules = DecisionScript.RuleOf(surface.ZoneCode, rule);
		}

		return script;
	}

	/// <summary>
	/// Wraps the values in a successful result.
	/// </summary>
	/// <typeparam name="T">The type of the converted value.</typeparam>
	/// <param name="values">Items to wrap in a successful result.</param>
	/// <returns>Successful result.</returns>
	private static Pivot.Framework.Domain.Shared.Result<IReadOnlyList<T>> Listed<T>(T[] values)
	{
		return Pivot.Framework.Domain.Shared.Result.Success<IReadOnlyList<T>>(values);
	}

	/// <summary>
	/// Creates a context whose municipality accepts the card on every street.
	/// </summary>
	/// <returns>Decision context.</returns>
	private static DecisionContext WholeMunicipality() => ZoneBuilder.Context(MunicipalityKind.Whole);
	#endregion

	#region Precondition Tests
	/// <summary>
	/// Verifies that without a card the answer is "can't verify" and nothing is fetched.
	/// </summary>
	[Fact]
	public void Begin_NoCard_ShouldCantVerifyWithoutAskingAnySource()
	{
		var script = new DecisionScript();
		var context = new DecisionContext(null, ZoneBuilder.Municipality(MunicipalityKind.Whole), null, null);

		var decision = Decide(script, ZoneBuilder.Question(context));

		decision.Verdict.Should().Be(Verdict.CantVerify);
		decision.Reason.Should().Be(Of(ReasonCode.NoCard));
		script.Asked.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an expired card is answered with "pay" and the date it expired.
	/// </summary>
	[Fact]
	public void Begin_ExpiredCard_ShouldAnswerPayWithTheExpiryDate()
	{
		var script = new DecisionScript();

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality(), now: new DateTimeOffset(2028, 1, 5, 11, 0, 0, TimeSpan.FromHours(1))));

		decision.Verdict.Should().Be(Verdict.Pay);
		decision.Reason.Should().Be(Of(ReasonCode.CardExpired, ReasonArgument.Date("2027-12-31")));
		script.Asked.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that being offline gives "can't verify".
	/// </summary>
	[Fact]
	public void Begin_Offline_ShouldCantVerify()
	{
		var decision = Decide(new DecisionScript(), ZoneBuilder.Question(WholeMunicipality(), isOnline: false));

		decision.Verdict.Should().Be(Verdict.CantVerify);
		decision.Reason.Should().Be(Of(ReasonCode.Offline));
	}

	/// <summary>
	/// Verifies that a GPS fix worse than 25 m gives "can't verify" with the rounded accuracy.
	/// </summary>
	[Fact]
	public void Begin_PoorGps_ShouldCantVerifyWithTheAccuracy()
	{
		var script = new DecisionScript();

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality(), accuracy: 25.5));

		decision.Reason.Should().Be(Of(ReasonCode.GpsNotPrecise, ReasonArgument.Metres(26), ReasonArgument.Metres(25)));
		script.Asked.Should().BeEmpty();
	}
	#endregion

	#region Source Failure Tests
	/// <summary>
	/// Verifies that a failed surfaces request gives "can't verify" with the reason and no zone.
	/// </summary>
	[Fact]
	public void Decide_SurfacesFail_ShouldCantVerifyWithTheReason()
	{
		var script = new DecisionScript { Zones = DecisionScript.Failed<IReadOnlyList<ZoneSurface>>("parking.brussels HTTP 500") };

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.CantVerify);
		decision.Reason.Should().Be(Of(ReasonCode.SourceUnreachable));
		decision.Zone.Should().BeNull();
		script.Asked.Should().Equal("zones");
	}

	/// <summary>
	/// Verifies that a place far from every surface is not taken to be on a street.
	/// </summary>
	[Fact]
	public void Decide_NoSurfaceNearby_ShouldAskForThePinOnTheStreet()
	{
		var far = ZoneBuilder.Surface("Rue Lointaine", 4, center: new GeoPoint(50.8350, 4.3606));
		var script = ScriptFor(far);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Reason.Should().Be(Of(ReasonCode.OffStreet));
		decision.IsOffStreet.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a failed reserved-spaces request gives "can't verify" that keeps only the street.
	/// </summary>
	[Fact]
	public void Decide_SpacesFail_ShouldCantVerifyAndDropTheTariff()
	{
		var surface = ZoneBuilder.Surface("Rue Test", 4);
		var script = ScriptFor(surface, RuleBuilder.Create(ZoneType.Derogation));
		script.Spaces = DecisionScript.Failed<IReadOnlyList<ReservedSpace>>("spaces down");

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.CantVerify);
		decision.Reason.Should().Be(Of(ReasonCode.ReservedSpacesUnreachable));
		decision.TariffRule.Should().BeNull();
		decision.Zone!.Surface.Should().Be(surface);
		decision.Zone.Rule.Should().BeNull();
	}
	#endregion

	#region Zone Type Tests
	/// <summary>
	/// Verifies that an unregulated surface is free for everyone and needs no rule.
	/// </summary>
	[Fact]
	public void Decide_UnregulatedSurface_ShouldBeFreeWithoutFetchingARule()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 0));

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.Free);
		decision.Reason.Should().Be(Of(ReasonCode.FreeZone, Street));
		script.Asked.Should().Equal("zones", "spaces", "works");
	}

	/// <summary>
	/// Verifies that a red zone is paid whatever the card, and that the tariff of the rule is added.
	/// </summary>
	[Fact]
	public void Decide_RedZoneDuringPaidHours_ShouldPayAndShowTheTariff()
	{
		var rule = RuleBuilder.Create(ZoneType.Payable);
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 1), rule);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.Pay);
		decision.Status.Should().Be(SpotStatus.Pay);
		decision.Reason.Should().Be(Then(Of(ReasonCode.PayZone, Street, ReasonArgument.Colour(1)), ReasonCode.PayHint));
		decision.TariffRule.Should().Be(rule);
		decision.PaidHoursVerdict.Should().BeNull();
	}

	/// <summary>
	/// Verifies that outside the paid hours "pay" becomes "free now", with the schedule and when it starts again.
	/// </summary>
	[Fact]
	public void Decide_RedZoneOnSunday_ShouldBeFreeNowAndKeepTheEarlierAnswerAsANote()
	{
		var rule = RuleBuilder.Create(ZoneType.Payable);
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 1), rule);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality(), now: Sunday));

		decision.Verdict.Should().Be(Verdict.FreeNow);
		decision.PaidHoursVerdict.Should().Be(Verdict.Pay);
		decision.Reason.Should().Be(Of(
			ReasonCode.NoNeedToPay,
			Nested(ReasonCode.PaidParking),
			ReasonArgument.Rule(rule),
			ReasonArgument.Raw(string.Empty),
			Nested(ReasonCode.StartsAgain, ReasonArgument.Moment(new PaidMoment(1, DayOfWeek.Monday, "09:00")))));
		decision.Notes.Should().Equal(Of(ReasonCode.DuringPaidHours, ReasonArgument.Nested(Then(Of(ReasonCode.PayZone, Street, ReasonArgument.Colour(1)), ReasonCode.PayHint))));
	}

	/// <summary>
	/// Verifies that an orange zone without a rule cannot be told and is not guessed.
	/// </summary>
	[Fact]
	public void Decide_OrangeZoneWithoutRule_ShouldCantVerify()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 2, zoneCode: null));

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.CantVerify);
		decision.Reason.Should().Be(Of(ReasonCode.ZoneRulesUnchecked, Street, ReasonArgument.Colour(2)));
	}

	/// <summary>
	/// Verifies that an event zone is not decided by the normal rules.
	/// </summary>
	[Fact]
	public void Decide_EventZone_ShouldCantVerifyAndFollowTheSigns()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 6, zoneCode: null));

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Reason.Should().Be(Of(ReasonCode.EventZone, Street));
	}

	/// <summary>
	/// Verifies that a reserved zone names its use and that residents' cards are not valid.
	/// </summary>
	[Fact]
	public void Decide_ReservedZone_ShouldPayAndNameTheUse()
	{
		var rule = RuleBuilder.Create(ZoneType.Reserved) with { Name = "Car-sharing" };
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 2), rule);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Reason.Should().Be(Of(ReasonCode.ReservedZone, Street, ReasonArgument.Raw("Car-sharing")));
	}

	/// <summary>
	/// Verifies that a rule that could not be read is mentioned and that the app then assumes paid hours apply.
	/// </summary>
	[Fact]
	public void Decide_RuleFails_ShouldAddANoteAndAssumeThePaidHoursApply()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 1));
		script.Rules = DecisionScript.Failed<IReadOnlyDictionary<string, ParkingRule>>("rules down");

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality(), now: Sunday));

		decision.Verdict.Should().Be(Verdict.Pay);
		decision.Notes.Should().Equal(Of(ReasonCode.PaidHoursUnreachable));
	}
	#endregion

	#region Card Scope Tests
	/// <summary>
	/// Verifies that a whole-municipality card is valid in a card zone of its municipality.
	/// </summary>
	[Fact]
	public void Decide_GreenZoneOfAWholeMunicipalityCard_ShouldBeFree()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.Free);
		decision.Reason.Should().Be(Of(ReasonCode.PlaceWithReason, Street, Nested(ReasonCode.WholeMunicipality, Testville)));
	}

	/// <summary>
	/// Verifies that a blue zone outside the card's scope asks for a parking disc.
	/// </summary>
	[Fact]
	public void Decide_BlueZoneOfAnotherMunicipality_ShouldAskForTheDisc()
	{
		var surface = ZoneBuilder.Surface("Rue Test", 5, municipality: "UCCLE");
		var script = ScriptFor(surface, RuleBuilder.Create(ZoneType.Disk));

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.ParkingDisc);
		decision.Reason.Should().Be(Then(Of(ReasonCode.NotCoveredByScope, Street, Nested(ReasonCode.OtherMunicipality, ReasonArgument.Name("Uccle"), Testville)), ReasonCode.DiscHint));
	}

	/// <summary>
	/// Verifies that a municipality that does not publish its sectors gives "check your card" with its note.
	/// </summary>
	[Fact]
	public void Decide_UnknownMunicipalityKind_ShouldAskTheUserToCheckTheCard()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));

		var decision = Decide(script, ZoneBuilder.Question(ZoneBuilder.Context(MunicipalityKind.Unknown)));

		decision.Verdict.Should().Be(Verdict.CheckCard);
		decision.Reason.Should().Be(Of(ReasonCode.PlaceWithReason, Street, Nested(ReasonCode.MunicipalityNote, ReasonArgument.Raw("Uccle"))));
	}

	/// <summary>
	/// Verifies that an area-based card without chosen areas asks the user to choose them, without fetching the areas of the map.
	/// </summary>
	[Fact]
	public void Decide_MaillesCardWithoutAreas_ShouldAskTheUserToChooseThem()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Mailles = Listed(Array.Empty<SectorMaille>());

		var decision = Decide(script, ZoneBuilder.Question(ZoneBuilder.Context(MunicipalityKind.Mailles)));

		decision.Verdict.Should().Be(Verdict.CheckCard);
		decision.Reason.Should().Be(Of(ReasonCode.PlaceWithReason, Street, Nested(ReasonCode.ChooseMailles)));
		script.Asked.Should().Contain("mailles");
	}

	/// <summary>
	/// Verifies that a failed sector-areas request gives "can't verify" with the reason.
	/// </summary>
	[Fact]
	public void Decide_MaillesFail_ShouldCantVerifyWithTheReason()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Mailles = DecisionScript.Failed<IReadOnlyList<SectorMaille>>("maille down");

		var decision = Decide(script, ZoneBuilder.Question(ZoneBuilder.Context(MunicipalityKind.Mailles)));

		decision.Reason.Should().Be(Of(ReasonCode.SectorMapUnreachable));
	}
	#endregion

	#region Reserved Space Tests
	/// <summary>
	/// Verifies that standing on a reserved space gives "reserved" whatever the card, keeping the earlier explanation.
	/// </summary>
	[Fact]
	public void Decide_OnADeliverySpace_ShouldBeReserved()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Spaces = Listed([new ReservedSpace(ZoneBuilder.Here, 1)]);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.Reserved);
		decision.Status.Should().Be(SpotStatus.Pay);
		decision.Reason.Should().Be(Of(ReasonCode.ReservedSpace, ReasonArgument.Reservation(1), Nested(ReasonCode.PlaceWithReason, Street, Nested(ReasonCode.WholeMunicipality, Testville))));
		decision.ReservedSpace!.ReservationType.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a reserved space nearby but not under the user is only a warning.
	/// </summary>
	[Fact]
	public void Decide_NearADeliverySpace_ShouldWarnButStayFree()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		var nearby = new GeoPoint(ZoneBuilder.Here.Latitude + 0.00003, ZoneBuilder.Here.Longitude);
		script.Spaces = Listed([new ReservedSpace(nearby, 1)]);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.Free);
		decision.Notes.Should().ContainSingle().Which.Should().Be(Of(ReasonCode.ReservedSpaceNearby, ReasonArgument.Reservation(1), ReasonArgument.Metres(3)));
	}

	/// <summary>
	/// Verifies that a time-limited space turns "free" into "time limited" and says why.
	/// </summary>
	[Fact]
	public void Decide_OnATimeLimitedSpace_ShouldBeTimeLimited()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Spaces = Listed([new ReservedSpace(ZoneBuilder.Here, 16)]);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.TimeLimited);
		decision.Status.Should().Be(SpotStatus.Unknown);
		decision.Notes.Should().Equal(Of(ReasonCode.TimeLimitedSpace, ReasonArgument.Reservation(16)));
	}
	#endregion

	#region Roadworks Tests
	/// <summary>
	/// Verifies that roadworks at the place are reported with where and until when.
	/// </summary>
	[Fact]
	public void Decide_RoadworksAtThePlace_ShouldAddANote()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Works = Listed([new WorkItem(WorkKind.Works, [ZoneBuilder.Here], null, "Travaux", "Rue Test", "2026-12-18")]);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Notes.Should().Equal(Of(ReasonCode.Roadworks, ReasonArgument.Raw("Travaux"), Nested(ReasonCode.RoadworksPlace, ReasonArgument.Raw("Rue Test")), Nested(ReasonCode.RoadworksUntil, ReasonArgument.Date("2026-12-18"))));
	}

	/// <summary>
	/// Verifies that an item without a title is reported with a default title by kind, written later in the language of the driver.
	/// </summary>
	/// <param name="kind">The kind of item.</param>
	/// <param name="titleCode">The code of the default title.</param>
	[Theory]
	[InlineData(WorkKind.Works, ReasonCode.RoadworksDefaultTitle)]
	[InlineData(WorkKind.Event, ReasonCode.EventDefaultTitle)]
	public void Decide_ItemWithoutTitle_ShouldUseTheDefaultTitleOfItsKind(WorkKind kind, ReasonCode titleCode)
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Works = Listed([new WorkItem(kind, [ZoneBuilder.Here], null, string.Empty, string.Empty, null)]);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Notes.Should().Equal(Of(ReasonCode.Roadworks, Nested(titleCode), ReasonArgument.Raw(string.Empty), ReasonArgument.Raw(string.Empty)));
	}

	/// <summary>
	/// Verifies that roadworks far away are not reported.
	/// </summary>
	[Fact]
	public void Decide_RoadworksFarAway_ShouldAddNoNote()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Works = Listed([new WorkItem(WorkKind.Works, [new GeoPoint(50.83, 4.37)], null, "Travaux", string.Empty, null)]);

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Notes.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed roadworks request is reported in a note and does not change the answer.
	/// </summary>
	[Fact]
	public void Decide_RoadworksFail_ShouldAddANoteAndKeepTheAnswer()
	{
		var script = ScriptFor(ZoneBuilder.Surface("Rue Test", 4), RuleBuilder.Create(ZoneType.Derogation));
		script.Works = DecisionScript.Failed<IReadOnlyList<WorkItem>>("roadworks HTTP 503");

		var decision = Decide(script, ZoneBuilder.Question(WholeMunicipality()));

		decision.Verdict.Should().Be(Verdict.Free);
		decision.Notes.Should().Equal(Of(ReasonCode.RoadworksUnreachable));
	}
	#endregion
}
