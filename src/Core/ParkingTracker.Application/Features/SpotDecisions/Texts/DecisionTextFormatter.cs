using System.Globalization;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.StreetSides;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Application.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the answer of a spot check in the language of the user (ADR-0044, section 5): the Domain gives a verdict, codes
///              and typed arguments, and this formatter turns them into sentences from the <c>DecisionTexts</c> files in English,
///              French and Dutch. Names are written in Dutch for Dutch and in French for French and English. The English sentences
///              are the ones of the first version of the app, so that the recorded parity data still matches.
/// </summary>
public static class DecisionTextFormatter
{
	#region Constants
	/// <summary>
	/// The language code of Dutch, which picks the Dutch names of places.
	/// </summary>
	private const string DutchLanguage = "nl";

	/// <summary>
	/// Separator between the parts of the tariff text.
	/// </summary>
	private const string PartSeparator = " · ";

	/// <summary>
	/// Number of days of a Monday to Saturday schedule.
	/// </summary>
	private const int MondayToSaturdayDays = 6;

	/// <summary>
	/// Number of days of a week.
	/// </summary>
	private const int DaysPerWeek = 7;

	/// <summary>
	/// Number of minutes of an hour.
	/// </summary>
	private const int MinutesPerHour = 60;

	/// <summary>
	/// Number of characters of <c>HH:mm</c> kept from an hour such as <c>09:00:00</c>.
	/// </summary>
	private const int HourTextLength = 5;

	/// <summary>
	/// The words, in the French lists of the City, that a range runs to the end of the street.
	/// </summary>
	private const string ToEndWords = "à fin"; // not-user-text: a phrase of the French lists of the City, matched in data and never shown
	#endregion

	#region Static Instances
	/// <summary>
	/// The weekdays in the order the schedule lists them, Monday first and Sunday last.
	/// </summary>
	private static readonly DayOfWeek[] Weekdays =
	[
		DayOfWeek.Monday,
		DayOfWeek.Tuesday,
		DayOfWeek.Wednesday,
		DayOfWeek.Thursday,
		DayOfWeek.Friday,
		DayOfWeek.Saturday,
		DayOfWeek.Sunday,
	];

	/// <summary>
	/// The verdicts that have a friendly headline of their own; the others use their title.
	/// </summary>
	private static readonly HashSet<Verdict> HeadlineVerdicts =
	[
		Verdict.Free,
		Verdict.FreeNow,
		Verdict.Pay,
		Verdict.Reserved,
		Verdict.CheckNumber,
		Verdict.TimeLimited,
		Verdict.ParkingDisc,
		Verdict.CantVerify,
	];
	#endregion

	#region Public Methods
	/// <summary>
	/// Writes the explanation of a decision.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The explanation.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Detail(SpotDecision decision, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return Reason(decision.Reason, culture);
	}

	/// <summary>
	/// Writes the notes of a decision.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The notes, most important first.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> Notes(SpotDecision decision, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return decision.Notes.Select(note => Reason(note, culture)).ToList();
	}

	/// <summary>
	/// Writes the problem of the card state or the official list, or any other reason, as a sentence.
	/// </summary>
	/// <param name="reason">The reason.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The sentence.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Reason(DecisionReason reason, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(reason);
		ArgumentNullException.ThrowIfNull(culture);
		return ReasonWriter.Write(reason, culture);
	}

	/// <summary>
	/// Writes the headline of a decision in capitals, for example <c>FREE ✓</c> or <c>PAY</c>.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The headline.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Title(SpotDecision decision, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return Title(decision.Verdict, culture);
	}

	/// <summary>
	/// Writes the headline of a verdict in capitals.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The headline.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Title(Verdict verdict, CultureInfo culture) => DecisionTextLookup.Get($"Title_{verdict}", culture);

	/// <summary>
	/// Writes the friendly headline of a decision, for example <c>Paid parking</c>: the line shown in the status block, saved with a
	/// parked car. A verdict without a friendly headline keeps its title.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The headline.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Headline(SpotDecision decision, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return IsFreeForAnother(decision) ? DecisionTextLookup.Get("Headline_FreeShared", culture) : Headline(decision.Verdict, culture);
	}

	/// <summary>
	/// Writes the friendly headline of a verdict; a verdict without one keeps its title.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The headline.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Headline(Verdict verdict, CultureInfo culture)
	{
		return HeadlineVerdicts.Contains(verdict) ? DecisionTextLookup.Get($"Headline_{verdict}", culture) : Title(verdict, culture);
	}

	/// <summary>
	/// Writes the title of a decision as the verdict banner shows it, for example <c>Free with your card</c> or <c>Pay here</c>.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The title in sentence case.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string BannerTitle(SpotDecision decision, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(decision);
		if (decision.Verdict == Verdict.TimeLimited && Minutes(decision.Zone?.Rule?.MaxTime, culture) is { } limit)
		{
			return string.Format(culture, DecisionTextLookup.Get("Banner_TimeLimitedFor", culture), limit);
		}

		return DecisionTextLookup.Get(IsFreeForAnother(decision) ? "Banner_FreeShared" : $"Banner_{decision.Verdict}", culture);
	}

	/// <summary>
	/// Writes the title of the parking alert: the verdict first, in the words of the banner, and for a pay zone with the reason, so
	/// that the lock screen says what happened to the car.
	/// </summary>
	/// <param name="decision">The decision for the place where the car stopped.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The title in sentence case.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string AlertTitle(SpotDecision decision, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return decision.Verdict == Verdict.Pay ? DecisionTextLookup.Get("Alert_Pay", culture) : BannerTitle(decision, culture);
	}

	/// <summary>
	/// Writes the short tariff description: the price or the blue disc, the free minutes, the maximum stay, the schedule and the fine.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>For example <c>€3,60/h · first 20 min free · max 4 h 30 · Mon–Sat 09:00–21:00 · fine €47,00</c>; <see langword="null"/> when the zone has no rule.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string? Tariff(SpotDecision decision, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return decision.TariffRule is { } rule ? Tariff(rule, culture) : null;
	}

	/// <summary>
	/// Writes the short tariff description of a rule.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The tariff on one line.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Tariff(ParkingRule rule, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(rule);
		ArgumentNullException.ThrowIfNull(culture);
		var parts = new List<string>();
		if (rule.Type == ZoneType.Disk)
		{
			parts.Add(DecisionTextLookup.Get("TariffBlueDisc", culture));
		}
		else if (rule.Charge60 is { } hourly)
		{
			parts.Add($"{Euro(hourly)}/h");
		}

		if (rule.FreeTime is { } free and not 0)
		{
			parts.Add(string.Format(culture, DecisionTextLookup.Get("TariffFreeMinutes", culture), free));
		}

		if (Minutes(rule.MaxTime, culture) is { } maximum)
		{
			parts.Add(string.Format(culture, DecisionTextLookup.Get("TariffMax", culture), maximum));
		}

		parts.Add(Schedule(rule, culture));
		if (rule.Fee is { } fee)
		{
			parts.Add(string.Format(culture, DecisionTextLookup.Get("TariffFine", culture), Euro(fee)));
		}

		return string.Join(PartSeparator, parts);
	}

	/// <summary>
	/// Writes the days and hours of a rule: <c>Mon–Sat 09:00–21:00</c>, <c>every day</c> or a list of days, with the weekday names of the
	/// language. The hours are written only when both the start and the end are known.
	/// </summary>
	/// <param name="rule">Parking rule to describe.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The schedule text.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Schedule(ParkingRule rule, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(rule);
		ArgumentNullException.ThrowIfNull(culture);
		var days = Weekdays.Where(day => rule.PaidDays.Contains(day)).ToList();
		var span = SpanOf(days, rule, culture);
		var hasHours = !string.IsNullOrEmpty(rule.StartHour) && rule.EndHour is not null;
		return hasHours ? $"{span} {Truncate(rule.StartHour)}–{Truncate(rule.EndHour)}" : span;
	}

	/// <summary>
	/// Writes a length of time given in minutes, for example <c>2 h</c>, <c>1 h 30</c> or <c>45 min</c>.
	/// </summary>
	/// <param name="minutes">Minutes, or null when no limit applies.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The length as text, or <see langword="null"/> when there are no minutes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string? Minutes(int? minutes, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return minutes switch
		{
			null or 0 => null,
			{ } total when total % MinutesPerHour == 0 => string.Format(culture, DecisionTextLookup.Get("DurationHours", culture), total / MinutesPerHour),
			{ } total when total > MinutesPerHour => string.Format(culture, DecisionTextLookup.Get("DurationHoursMinutes", culture), total / MinutesPerHour, total % MinutesPerHour),
			{ } total => string.Format(culture, DecisionTextLookup.Get("DurationMinutes", culture), total),
		};
	}

	/// <summary>
	/// Writes the suggestion of the nearest free spot that closes the alert of a parked car, for example <c>Nearest free spot for you: Rue X 12-20, 150 m.</c>.
	/// </summary>
	/// <param name="label">The label of the spot.</param>
	/// <param name="metres">The distance to the spot in metres; it is rounded to whole metres.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The suggestion.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string NearestFreeSpot(string label, double metres, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(label);
		ArgumentNullException.ThrowIfNull(culture);
		var wholeMetres = Math.Round(metres, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
		return string.Format(culture, DecisionTextLookup.Get("NearestFreeSpot", culture), label, wholeMetres);
	}

	/// <summary>
	/// Writes the name of a zone for its chip, for example <c>green zone</c>.
	/// </summary>
	/// <param name="colourCode">The <c>typreg</c> colour code, or <see langword="null"/>.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The name of the zone; the colour is <c>unknown</c> when the code is missing or unknown.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string ZoneName(int? colourCode, CultureInfo culture)
	{
		var colour = Colour(colourCode, culture);
		return string.Format(culture, DecisionTextLookup.Get("ZoneName", culture), colour.Length == 0 ? DecisionTextLookup.Get("Colour_Unknown", culture) : colour);
	}

	/// <summary>
	/// Writes the name of a zone colour, for example <c>green</c>.
	/// </summary>
	/// <param name="colourCode">The <c>typreg</c> colour code, or <see langword="null"/>.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The name; empty when the code is missing or unknown.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Colour(int? colourCode, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return colourCode is { } code ? DecisionTextLookup.Find($"Colour_{code}", culture) ?? string.Empty : string.Empty;
	}

	/// <summary>
	/// Writes the name of the reservation type of a parking space, with its emoji, for example <c>🚚 Delivery space</c>.
	/// </summary>
	/// <param name="reservationType">The <c>typres</c> value.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The name; the words for a reserved space when the type has no text of its own.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Reservation(int reservationType, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return DecisionTextLookup.Find($"Reservation_{reservationType}", culture) ?? DecisionTextLookup.Get("ReservationUnknown", culture);
	}

	/// <summary>
	/// Tells whether a culture writes Dutch, so that places are named in Dutch.
	/// </summary>
	/// <param name="culture">The culture.</param>
	/// <returns><see langword="true"/> for Dutch.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static bool IsDutch(CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return string.Equals(culture.TwoLetterISOLanguageName, DutchLanguage, StringComparison.Ordinal);
	}

	/// <summary>
	/// Writes an amount in euros with two decimals and a comma, whatever the language. The amounts come from the Brussels Mobility API
	/// as decimal numbers with at most two decimals; an amount with more decimals is rounded to two (midpoints away from zero).
	/// </summary>
	/// <param name="amount">Amount in euros.</param>
	/// <returns>For example <c>€3,60</c>.</returns>
	public static string Euro(decimal amount)
	{
		return "€" + amount.ToString("F2", CultureInfo.InvariantCulture).Replace('.', ',');
	}

	/// <summary>
	/// Writes how a side of a street is treated: the whole side, not covered, a condition or the ranges as the list prints them.
	/// </summary>
	/// <param name="kind">How the side is treated.</param>
	/// <param name="text">The rule as the list prints it.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The rule of the side.</returns>
	internal static string Side(SideRuleKind kind, string text, CultureInfo culture)
	{
		return kind switch
		{
			SideRuleKind.All => DecisionTextLookup.Get("SideWhole", culture),
			SideRuleKind.None => DecisionTextLookup.Get("SideNotCovered", culture),
			SideRuleKind.Ranges => text.Replace(ToEndWords, DecisionTextLookup.Get("SideToEnd", culture), StringComparison.Ordinal),
			_ => text,
		};
	}

	/// <summary>
	/// Writes a moment: today, tomorrow or the name of the day, with the hour.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>For example <c>tomorrow 09:00</c> or <c>Monday 09:00</c>.</returns>
	internal static string Moment(PaidMoment moment, CultureInfo culture)
	{
		return moment.DaysAhead switch
		{
			0 => string.Format(culture, DecisionTextLookup.Get("MomentToday", culture), moment.Hour),
			1 => string.Format(culture, DecisionTextLookup.Get("MomentTomorrow", culture), moment.Hour),
			_ => string.Format(culture, DecisionTextLookup.Get("MomentWeekday", culture), DecisionTextLookup.Get($"DayFull_{(int)moment.Day}", culture), moment.Hour),
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Says whether the decision tells the second person of a shared car that the car stands free: no card of theirs is in play, so the
	/// words do not say "for you".
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <returns>Whether it does.</returns>
	private static bool IsFreeForAnother(SpotDecision decision)
	{
		return decision.Verdict == Verdict.Free && decision.Reason.Code is ReasonCode.SharedAnswer or ReasonCode.SharedAnswerNext or ReasonCode.SharedPaidUntil;
	}

	/// <summary>
	/// Builds the text of the span of days a rule applies to.
	/// </summary>
	/// <param name="days">Paid days, Monday first.</param>
	/// <param name="rule">Parking rule to describe.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The span of days as text.</returns>
	private static string SpanOf(List<DayOfWeek> days, ParkingRule rule, CultureInfo culture)
	{
		var names = culture.DateTimeFormat;
		if (days.Count == MondayToSaturdayDays && !rule.PaidDays.Contains(DayOfWeek.Sunday))
		{
			return $"{names.GetAbbreviatedDayName(DayOfWeek.Monday)}–{names.GetAbbreviatedDayName(DayOfWeek.Saturday)}";
		}

		return days.Count == DaysPerWeek
			? DecisionTextLookup.Get("ScheduleEveryDay", culture)
			: string.Join(", ", days.Select(day => ShortDayName(day, culture)));
	}

	/// <summary>
	/// Gives the short name of a day from the resources, so it does not depend on the culture data of the platform.
	/// </summary>
	/// <param name="day">The day.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The short name, for example <c>Mon</c>.</returns>
	private static string ShortDayName(DayOfWeek day, CultureInfo culture)
	{
		return DecisionTextLookup.Get($"DayShort_{(int)day}", culture);
	}

	/// <summary>
	/// Keeps the first characters of an hour such as <c>09:00:00</c>.
	/// </summary>
	/// <param name="hour">The hour as the API sends it.</param>
	/// <returns>The hour as <c>HH:mm</c>; empty for no hour.</returns>
	private static string Truncate(string? hour)
	{
		var value = hour ?? string.Empty;
		return value.Length <= HourTextLength ? value : value[..HourTextLength];
	}
	#endregion
}
