using System.Globalization;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Application.Tests.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="DecisionTextFormatter"/>: every reason code is written in English, French and Dutch, the
///              English sentences are the ones of the first version, the Dutch texts use the Dutch street names, and the tariff, the
///              schedule, the dates and the nested reasons are written in the language asked.
/// </summary>
public sealed class DecisionTextFormatterTests
{
	#region Static Instances
	/// <summary>
	/// English.
	/// </summary>
	private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

	/// <summary>
	/// French.
	/// </summary>
	private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr");

	/// <summary>
	/// Dutch.
	/// </summary>
	private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl");
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Gives every reason code, so that a theory covers them all.
	/// </summary>
	/// <returns>One row per code.</returns>
	public static TheoryData<ReasonCode> AllCodes()
	{
		var data = new TheoryData<ReasonCode>();
		foreach (var code in Enum.GetValues<ReasonCode>())
		{
			data.Add(code);
		}

		return data;
	}

	/// <summary>
	/// Builds a rule with the tariff values of a test.
	/// </summary>
	/// <param name="type">The zone type.</param>
	/// <param name="days">The paid days.</param>
	/// <param name="charge">The price per hour.</param>
	/// <param name="free">The free minutes.</param>
	/// <param name="max">The maximum stay in minutes.</param>
	/// <param name="fee">The fine.</param>
	/// <param name="start">The start hour.</param>
	/// <param name="end">The end hour.</param>
	/// <returns>The rule.</returns>
	private static ParkingRule With(
		ZoneType? type = ZoneType.Payable,
		IReadOnlySet<DayOfWeek>? days = null,
		decimal? charge = null,
		int? free = null,
		int? max = null,
		decimal? fee = null,
		string? start = "09:00:00",
		string? end = "21:00:00")
	{
		return new ParkingRule(type, null, days ?? ReasonSamples.Rule.PaidDays, start, end, false, charge, free, max, fee);
	}
	#endregion

	#region Reason Tests
	/// <summary>
	/// Verifies that every reason code gives a sentence in every language, with no placeholder left.
	/// </summary>
	/// <param name="code">The code.</param>
	[Theory]
	[MemberData(nameof(AllCodes))]
	public void Reason_EveryCode_ShouldWriteAFinishedSentenceInEveryLanguage(ReasonCode code)
	{
		var reason = ReasonSamples.For(code);

		foreach (var culture in new[] { English, French, Dutch })
		{
			var text = DecisionTextFormatter.Reason(reason, culture);

			text.Should().NotBeNullOrWhiteSpace($"{code} in {culture.Name}");
			text.Should().NotContain("{", $"{code} in {culture.Name}");
			text.Should().NotContain("}", $"{code} in {culture.Name}");
		}
	}

	/// <summary>
	/// Verifies that the Dutch text names the street in Dutch and the other languages in French.
	/// </summary>
	[Fact]
	public void Reason_StreetWithTwoNames_ShouldUseTheNameOfTheLanguage()
	{
		var reason = ReasonSamples.For(ReasonCode.FreeZone);

		DecisionTextFormatter.Reason(reason, Dutch).Should().Contain("Teststraat").And.NotContain("Rue Test");
		DecisionTextFormatter.Reason(reason, French).Should().Contain("Rue Test").And.NotContain("Teststraat");
		DecisionTextFormatter.Reason(reason, English).Should().Contain("Rue Test").And.NotContain("Teststraat");
	}

	/// <summary>
	/// Verifies a few sentences of the first version word for word.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <param name="expected">The English sentence.</param>
	[Theory]
	[InlineData(ReasonCode.Offline, "No internet connection. The app only answers with live data.")]
	[InlineData(ReasonCode.UnexpectedError, "Unexpected error.")]
	[InlineData(ReasonCode.OutsideAreas, "is outside the areas on your card")]
	[InlineData(ReasonCode.AtAreaLimit, "you are at the limit of your area Secteur A1: check the street signs")]
	public void Reason_FixedSentence_ShouldBeTheEnglishOfTheFirstVersion(ReasonCode code, string expected)
	{
		var reason = ReasonSamples.For(code);

		DecisionTextFormatter.Reason(reason, English).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a date is written as day, month and year in every language.
	/// </summary>
	[Fact]
	public void Reason_Date_ShouldBeWrittenDayMonthYear()
	{
		var reason = DecisionReason.Of(ReasonCode.CardExpired, ReasonArgument.Date("2026-11-15"));

		DecisionTextFormatter.Reason(reason, English).Should().Be("Your card expired on 15/11/2026.");
		DecisionTextFormatter.Reason(reason, French).Should().Contain("15/11/2026");
		DecisionTextFormatter.Reason(reason, Dutch).Should().Contain("15/11/2026");
	}

	/// <summary>
	/// Verifies that a reason inside another one is written in the same language.
	/// </summary>
	[Fact]
	public void Reason_NestedReason_ShouldBeWrittenInTheSameLanguage()
	{
		var reason = ReasonSamples.For(ReasonCode.PlaceWithReason);

		DecisionTextFormatter.Reason(reason, Dutch).Should().Contain("Teststraat").And.Contain(DecisionTextFormatter.Reason(DecisionReason.Of(ReasonCode.OutsideAreas), Dutch));
	}

	/// <summary>
	/// Verifies that a municipality note is written from its key, in English as the first version wrote it and in the other languages.
	/// </summary>
	[Fact]
	public void Reason_MunicipalityNote_ShouldBeWrittenFromItsKeyInEveryLanguage()
	{
		var reason = DecisionReason.Of(ReasonCode.MunicipalityNote, ReasonArgument.Raw("Etterbeek"));

		DecisionTextFormatter.Reason(reason, English).Should().Be("Etterbeek has no sectors: the residents' card is valid in the green zones of the whole municipality. Border streets with neighbouring municipalities need a specific card.");
		DecisionTextFormatter.Reason(reason, French).Should().StartWith("Etterbeek n'a pas de secteurs");
		DecisionTextFormatter.Reason(reason, Dutch).Should().StartWith("Etterbeek heeft geen sectoren");
	}

	/// <summary>
	/// Verifies that a note key without a text, or no key at all, gives an empty note instead of an error.
	/// </summary>
	/// <param name="key">The note key.</param>
	[Theory]
	[InlineData("NoSuchMunicipality")]
	[InlineData("")]
	public void Reason_MunicipalityNoteWithUnknownKey_ShouldBeEmpty(string key)
	{
		var reason = DecisionReason.Of(ReasonCode.MunicipalityNote, ReasonArgument.Raw(key));

		DecisionTextFormatter.Reason(reason, English).Should().BeEmpty();
		DecisionTextFormatter.Reason(reason, Dutch).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a moment names the day of the week in the language asked.
	/// </summary>
	[Fact]
	public void Reason_MomentInDays_ShouldNameTheWeekdayInTheLanguage()
	{
		var reason = ReasonSamples.For(ReasonCode.StartsAgain);

		DecisionTextFormatter.Reason(reason, English).Should().Contain("Monday 09:00");
		DecisionTextFormatter.Reason(reason, Dutch).Should().Contain("maandag 09:00");
		DecisionTextFormatter.Reason(reason, French).Should().Contain("lundi 09:00");
	}

	/// <summary>
	/// Verifies that a missing reason is refused.
	/// </summary>
	[Fact]
	public void Reason_Null_ShouldThrow()
	{
		var act = () => DecisionTextFormatter.Reason(null!, English); // exercising the guard clause

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Verdict Tests
	/// <summary>
	/// Verifies that every verdict has a title, a headline and a banner title in every language.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	[Theory]
	[InlineData(Verdict.Free)]
	[InlineData(Verdict.FreeNow)]
	[InlineData(Verdict.TimeLimited)]
	[InlineData(Verdict.Pay)]
	[InlineData(Verdict.Reserved)]
	[InlineData(Verdict.ParkingDisc)]
	[InlineData(Verdict.CheckNumber)]
	[InlineData(Verdict.CheckCard)]
	[InlineData(Verdict.CheckSigns)]
	[InlineData(Verdict.CantVerify)]
	public void Verdict_Any_ShouldHaveTextsInEveryLanguage(Verdict verdict)
	{
		var decision = SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.NoCard));

		foreach (var culture in new[] { English, French, Dutch })
		{
			DecisionTextFormatter.Title(decision, culture).Should().NotBeNullOrWhiteSpace();
			DecisionTextFormatter.Headline(decision, culture).Should().NotBeNullOrWhiteSpace();
			DecisionTextFormatter.BannerTitle(decision, culture).Should().NotBeNullOrWhiteSpace().And.NotContain("{");
		}
	}

	/// <summary>
	/// Verifies the English words of the first version for the pay verdict.
	/// </summary>
	[Fact]
	public void Verdict_Pay_ShouldUseTheEnglishWordsOfTheFirstVersion()
	{
		var decision = SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.NoCard));

		DecisionTextFormatter.Headline(decision, English).Should().Be("Paid parking");
		DecisionTextFormatter.AlertTitle(decision, English).Should().Be("Pay: you parked in a pay zone");
		DecisionTextFormatter.Headline(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.NoCard)), English).Should().Be("Free for you here");
	}

	/// <summary>
	/// Verifies that a time limit is named in the banner title, in the language asked.
	/// </summary>
	[Fact]
	public void BannerTitle_TimeLimitedWithMaximum_ShouldNameTheLimit()
	{
		var surface = new ZoneSurface("1", "Avenue Louise", "Louizalaan", "IXELLES", 1, null, new SurfaceShape([]));
		var zone = new ZoneReading(surface, With(max: 90), null);
		var decision = SpotDecision.Create(Verdict.TimeLimited, DecisionReason.Of(ReasonCode.NoCard), zone);

		DecisionTextFormatter.BannerTitle(decision, English).Should().Contain("1 h 30");
	}
	#endregion

	#region Tariff Tests
	/// <summary>
	/// Verifies the full tariff text of a red zone.
	/// </summary>
	[Fact]
	public void Tariff_FullPaidRule_ShouldListPriceFreeTimeMaxScheduleAndFine()
	{
		DecisionTextFormatter.Tariff(ReasonSamples.Rule, English).Should().Be("€3,60/h · first 20 min free · max 4 h 30 · Mon–Sat 09:00–21:00 · fine €47,00");
	}

	/// <summary>
	/// Verifies that the tariff is written in French and in Dutch, with the weekday names of the language.
	/// </summary>
	[Fact]
	public void Tariff_FullPaidRule_ShouldBeTranslated()
	{
		var french = DecisionTextFormatter.Tariff(ReasonSamples.Rule, French);
		var dutch = DecisionTextFormatter.Tariff(ReasonSamples.Rule, Dutch);

		french.Should().Contain("€3,60").And.Contain("lun").And.NotContain("first").And.NotContain("fine");
		dutch.Should().Contain("€3,60").And.Contain("ma").And.NotContain("first").And.NotContain("fine");
	}

	/// <summary>
	/// Verifies that a blue zone shows the blue disc instead of a price, whatever the charge.
	/// </summary>
	[Fact]
	public void Tariff_DiskRule_ShouldShowBlueDiscInsteadOfPrice()
	{
		var rule = With(ZoneType.Disk, charge: 2m, max: 120, end: "18:00:00");

		DecisionTextFormatter.Tariff(rule, English).Should().Be("Blue disc · max 2 h · Mon–Sat 09:00–18:00");
	}

	/// <summary>
	/// Verifies that a rule with nothing but a schedule shows only the schedule, and that a decision without a rule has no tariff.
	/// </summary>
	[Fact]
	public void Tariff_ScheduleOnlyOrNoRule_ShouldShowScheduleOrNull()
	{
		DecisionTextFormatter.Tariff(With(), English).Should().Be("Mon–Sat 09:00–21:00");
		DecisionTextFormatter.Tariff(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.NoCard)), English).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a zero charge is shown as a price while a zero free time and a zero maximum are left out.
	/// </summary>
	[Fact]
	public void Tariff_ZeroCharge_ShouldShowZeroEuroButOmitZeroFreeTimeAndMax()
	{
		DecisionTextFormatter.Tariff(With(charge: 0m, free: 0, max: 0), English).Should().Be("€0,00/h · Mon–Sat 09:00–21:00");
	}

	/// <summary>
	/// Verifies the euro format with two decimals and a comma.
	/// </summary>
	/// <param name="amount">Amount in euros.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData(3.6, "€3,60")]
	[InlineData(47, "€47,00")]
	[InlineData(0.5, "€0,50")]
	[InlineData(1234.5, "€1234,50")]
	public void Euro_Amount_ShouldUseTwoDecimalsAndComma(double amount, string expected)
	{
		DecisionTextFormatter.Euro((decimal)amount).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a midpoint beyond two decimals is rounded away from zero.
	/// </summary>
	[Fact]
	public void Euro_MidpointBeyondTwoDecimals_ShouldRoundAwayFromZero()
	{
		DecisionTextFormatter.Euro(2.675m).Should().Be("€2,68");
	}

	/// <summary>
	/// Verifies the maximum stay text for minutes, whole hours and hours with minutes.
	/// </summary>
	/// <param name="minutes">The maximum stay in minutes.</param>
	/// <param name="expected">The expected part of the text.</param>
	[Theory]
	[InlineData(20, "max 20 min")]
	[InlineData(60, "max 1 h")]
	[InlineData(90, "max 1 h 30")]
	[InlineData(120, "max 2 h")]
	[InlineData(270, "max 4 h 30")]
	[InlineData(45, "max 45 min")]
	public void Tariff_MaxTime_ShouldWriteMinutesAndHours(int minutes, string expected)
	{
		DecisionTextFormatter.Tariff(With(max: minutes), English).Should().StartWith(expected);
	}
	#endregion

	#region Zone Name Tests
	/// <summary>
	/// Verifies that the zone chip names the colour in the language asked, with the colour after the word zone in French.
	/// </summary>
	[Fact]
	public void ZoneName_KnownColour_ShouldBeWrittenInTheLanguage()
	{
		DecisionTextFormatter.ZoneName(4, English).Should().Be("green zone");
		DecisionTextFormatter.ZoneName(4, French).Should().StartWith("zone ");
		DecisionTextFormatter.ZoneName(4, Dutch).Should().EndWith(" zone");
		DecisionTextFormatter.ZoneName(4, French).Should().NotBe(DecisionTextFormatter.ZoneName(4, English));
	}

	/// <summary>
	/// Verifies that a missing or unknown colour code is written as unknown instead of an empty name.
	/// </summary>
	/// <param name="colourCode">A colour code that has no name.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(42)]
	public void ZoneName_UnknownColour_ShouldBeWrittenAsUnknown(int? colourCode)
	{
		DecisionTextFormatter.ZoneName(colourCode, English).Should().Be("unknown zone");
	}

	/// <summary>
	/// Verifies that a missing culture is refused.
	/// </summary>
	[Fact]
	public void ZoneName_NullCulture_ShouldThrow()
	{
		var act = () => DecisionTextFormatter.ZoneName(4, null!); // exercising the guard clause

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Nearest Free Spot Tests
	/// <summary>
	/// Verifies that the nearest free spot suggestion rounds the distance to whole metres and is written in each language.
	/// </summary>
	[Fact]
	public void NearestFreeSpot_Spot_ShouldBeWrittenInTheLanguageWithWholeMetres()
	{
		DecisionTextFormatter.NearestFreeSpot("Rue X 12-20", 149.5, English).Should().Be("Nearest free spot for you: Rue X 12-20, 150 m.");
		DecisionTextFormatter.NearestFreeSpot("Rue X 12-20", 149.5, French).Should().Be("Place gratuite la plus proche pour vous : Rue X 12-20, 150 m.");
		DecisionTextFormatter.NearestFreeSpot("Rue X 12-20", 149.5, Dutch).Should().Be("Dichtstbijzijnde gratis plek voor jou: Rue X 12-20, 150 m.");
	}

	/// <summary>
	/// Verifies that a missing label or culture is refused.
	/// </summary>
	[Fact]
	public void NearestFreeSpot_NullArgument_ShouldThrow()
	{
		var withoutLabel = () => DecisionTextFormatter.NearestFreeSpot(null!, 1, English); // exercising the guard clause
		var withoutCulture = () => DecisionTextFormatter.NearestFreeSpot("Rue X", 1, null!); // exercising the guard clause

		withoutLabel.Should().Throw<ArgumentNullException>();
		withoutCulture.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Schedule Tests
	/// <summary>
	/// Verifies the day spans: Monday to Saturday, every day and a list of days.
	/// </summary>
	[Fact]
	public void Schedule_DaySets_ShouldUseSpanOrList()
	{
		var weekdays = new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
		var everyDay = new HashSet<DayOfWeek>(ReasonSamples.Rule.PaidDays) { DayOfWeek.Sunday };
		var weekend = new HashSet<DayOfWeek> { DayOfWeek.Sunday, DayOfWeek.Saturday };

		DecisionTextFormatter.Schedule(With(days: weekdays), English).Should().Be("Mon, Tue, Wed, Thu, Fri 09:00–21:00");
		DecisionTextFormatter.Schedule(With(days: everyDay), English).Should().Be("every day 09:00–21:00");
		DecisionTextFormatter.Schedule(With(days: weekend), English).Should().Be("Sat, Sun 09:00–21:00");
		DecisionTextFormatter.Schedule(With(), English).Should().Be("Mon–Sat 09:00–21:00");
	}

	/// <summary>
	/// Verifies that the weekday names follow the language.
	/// </summary>
	[Fact]
	public void Schedule_Weekdays_ShouldUseTheNamesOfTheLanguage()
	{
		var weekend = new HashSet<DayOfWeek> { DayOfWeek.Sunday, DayOfWeek.Saturday };

		DecisionTextFormatter.Schedule(With(days: weekend), Dutch).Should().StartWith("za, zo");
		DecisionTextFormatter.Schedule(With(days: weekend), French).Should().StartWith("sam., dim.");
	}

	/// <summary>
	/// Verifies that every day has a short name in each language, so the names never depend on the culture data of the platform.
	/// </summary>
	/// <param name="language">The language to write in.</param>
	[Theory]
	[InlineData("en")]
	[InlineData("fr")]
	[InlineData("nl")]
	public void Schedule_EveryDay_ShouldHaveAShortNameInTheResources(string language)
	{
		var culture = CultureInfo.GetCultureInfo(language);
		var names = Enum.GetValues<DayOfWeek>().Select(day => DecisionTextFormatter.Schedule(With(days: new HashSet<DayOfWeek> { day }), culture)).ToList();

		names.Should().OnlyHaveUniqueItems().And.NotContain(name => name.StartsWith(' ') || name.Contains("DayShort", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the hours are left out when either end is unknown and that hours without seconds are kept as they are.
	/// </summary>
	[Fact]
	public void Schedule_UnknownOrShortHours_ShouldOmitOrKeepThem()
	{
		DecisionTextFormatter.Schedule(With(start: null, end: null), English).Should().Be("Mon–Sat");
		DecisionTextFormatter.Schedule(With(end: null), English).Should().Be("Mon–Sat");
		DecisionTextFormatter.Schedule(With(start: "09:00", end: "18:30"), English).Should().Be("Mon–Sat 09:00–18:30");
	}

	/// <summary>
	/// Verifies that a missing rule is refused.
	/// </summary>
	[Fact]
	public void Schedule_Null_ShouldThrow()
	{
		var act = () => DecisionTextFormatter.Schedule(null!, English); // exercising the guard clause

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
