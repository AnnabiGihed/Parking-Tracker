using System.Globalization;
using System.Text.RegularExpressions;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Text;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Domain.Features.PaidHours.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Answers whether paying (or a disc) is required at an instant under a parking rule, and when it starts again,
///              on the clocks of Brussels and with the Belgian public holidays.
/// </summary>
public static class PaidHours
{
	#region Constants
	/// <summary>
	/// How many days ahead <see cref="NextPaid"/> looks, today included.
	/// </summary>
	private const int LookAheadDays = 9;

	/// <summary>
	/// Days looked ahead by <see cref="NextStarts"/> for each start asked for: two weeks, so that a rule paid on one weekday only
	/// still finds its starts when holidays take some of those weeks away.
	/// </summary>
	private const int LookAheadDaysPerStart = 14;

	/// <summary>
	/// Number of characters of <c>HH:mm</c> kept from an hour such as <c>09:00:00</c>.
	/// </summary>
	internal const int HourTextLength = 5;
	#endregion

	#region Static Instances
	/// <summary>
	/// A time of day such as <c>09:00</c> or <c>09:00:00</c>.
	/// </summary>
	private static readonly Regex TimeOfDay = new("^(?<hours>[0-9]{1,2}):(?<minutes>[0-9]{2})", RegexOptions.CultureInvariant, RegexSettings.MatchTimeout);
	#endregion

	#region Public Methods
	/// <summary>
	/// Determines whether paying (or a disc) is required at an instant. An unknown rule means yes: the app never pretends it is free.
	/// </summary>
	/// <param name="rule">The rule of the zone, or <see langword="null"/> when unknown.</param>
	/// <param name="instant">The instant to check; use <c>TimeProvider.GetUtcNow()</c> for now.</param>
	/// <returns>
	/// <see langword="false"/> for a free zone, on a day the rule does not apply (public holidays included unless the rule applies
	/// on them) and outside the paid hours; otherwise <see langword="true"/>, also when the hours are unknown.
	/// </returns>
	public static bool IsPaidAt(ParkingRule? rule, DateTimeOffset instant)
	{
		if (rule is null)
		{
			return true;
		}

		if (rule.Type == ZoneType.Free)
		{
			return false;
		}

		var time = BrusselsTime.At(instant);
		if (!AppliesOn(rule, time))
		{
			return false;
		}

		var start = Minutes(rule.StartHour);
		var end = Minutes(rule.EndHour);
		return start is null || end is null || (time.MinuteOfDay >= start && time.MinuteOfDay < end);
	}

	/// <summary>
	/// Finds when paying starts next, within the next 9 days. The days are stepped on the Brussels calendar, so "tomorrow"
	/// is right around the daylight-saving changes, where a day lasts 23 or 25 hours.
	/// </summary>
	/// <param name="rule">The rule of the zone, or <see langword="null"/>.</param>
	/// <param name="instant">The instant to start from.</param>
	/// <returns>
	/// The moment, for example today at 09:00, tomorrow at 09:00 or Monday at 09:00; <see langword="null"/> when the rule
	/// has no start hour or no paid day comes within 9 days.
	/// </returns>
	public static PaidMoment? NextPaid(ParkingRule? rule, DateTimeOffset instant)
	{
		var start = Minutes(rule?.StartHour);
		if (rule is null || start is null)
		{
			return null;
		}

		var now = BrusselsTime.At(instant);
		for (var offset = 0; offset < LookAheadDays; offset++)
		{
			var date = now.Date.AddDays(offset);
			var time = new BrusselsTime(date, date.DayOfWeek, 0);
			if (!AppliesOn(rule, time) || (offset == 0 && now.MinuteOfDay >= start))
			{
				continue;
			}

			return new PaidMoment(offset, time.Day, Truncate(rule.StartHour, HourTextLength));
		}

		return null;
	}

	/// <summary>
	/// Finds the exact moments at which paying (or a disc) starts again, on the clocks of Brussels and therefore with the offset
	/// of summer or winter time of each day.
	/// </summary>
	/// <param name="rule">The rule of the zone, or <see langword="null"/>.</param>
	/// <param name="instant">The instant the starts have to come after.</param>
	/// <param name="count">How many starts to look for.</param>
	/// <returns>
	/// The starts strictly after <paramref name="instant"/>, earliest first. Empty for a <see langword="null"/> rule, a rule
	/// without a start hour or a free zone; fewer than <paramref name="count"/> when the paid days are too rare to be found
	/// within two weeks per start asked for.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
	public static IReadOnlyList<DateTimeOffset> NextStarts(ParkingRule? rule, DateTimeOffset instant, int count)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		var start = Minutes(rule?.StartHour);
		if (rule is null || rule.Type == ZoneType.Free || start is not { } minute || minute >= BrusselsTime.MinutesPerDay)
		{
			return [];
		}

		var today = BrusselsTime.At(instant).Date;
		var starts = new List<DateTimeOffset>(count);
		for (var offset = 0; offset < (count + 1) * LookAheadDaysPerStart && starts.Count < count; offset++)
		{
			var date = today.AddDays(offset);
			if (!AppliesOn(rule, new BrusselsTime(date, date.DayOfWeek, minute)))
			{
				continue;
			}

			var moment = BrusselsTime.InstantOf(date, minute);
			if (moment > instant)
			{
				starts.Add(moment);
			}
		}

		return starts;
	}

	/// <summary>
	/// Finds the next moment at which the paid hours end, on the clocks of Brussels.
	/// </summary>
	/// <param name="rule">The rule of the zone, or <see langword="null"/>.</param>
	/// <param name="instant">The instant the end has to come after.</param>
	/// <returns>
	/// The first end on a paid day strictly after <paramref name="instant"/>, within two weeks; <see langword="null"/> for a
	/// <see langword="null"/> rule, a free zone or a rule without an end hour before midnight.
	/// </returns>
	public static DateTimeOffset? NextEnd(ParkingRule? rule, DateTimeOffset instant)
	{
		var end = Minutes(rule?.EndHour);
		if (rule is null || rule.Type == ZoneType.Free || end is not { } minute || minute >= BrusselsTime.MinutesPerDay)
		{
			return null;
		}

		var today = BrusselsTime.At(instant).Date;
		for (var offset = 0; offset < LookAheadDaysPerStart; offset++)
		{
			var date = today.AddDays(offset);
			if (AppliesOn(rule, new BrusselsTime(date, date.DayOfWeek, minute)) && BrusselsTime.InstantOf(date, minute) is var moment && moment > instant)
			{
				return moment;
			}
		}

		return null;
	}

	/// <summary>
	/// Determines whether a rule applies on the day of a Brussels time: the weekday is paid and, on a public holiday, the
	/// rule also applies on holidays.
	/// </summary>
	/// <param name="rule">Parking rule whose paid days and hours are tested.</param>
	/// <param name="time">The Brussels time.</param>
	/// <returns><see langword="true"/> when payment can be required on that day.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rule"/> is <see langword="null"/>.</exception>
	public static bool AppliesOn(ParkingRule rule, BrusselsTime time)
	{
		ArgumentNullException.ThrowIfNull(rule);
		return rule.PaidDays.Contains(time.Day) && (rule.PaidOnHolidays || !BelgianHolidays.IsHoliday(time.Date));
	}
	#endregion

	#region Internal Methods
	/// <summary>
	/// Cuts a text to at most a number of characters.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <param name="length">The maximum length.</param>
	/// <returns>The first characters of the text; empty for <see langword="null"/>.</returns>
	internal static string Truncate(string? text, int length)
	{
		var value = text ?? string.Empty;
		return value.Length <= length ? value : value[..length];
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Converts a time of day written as hours and minutes into minutes since midnight.
	/// </summary>
	/// <param name="timeOfDay">The time of day.</param>
	/// <returns>The minutes since midnight, or <see langword="null"/> when the text is empty or not a time.</returns>
	private static int? Minutes(string? timeOfDay)
	{
		var match = TimeOfDay.Match(timeOfDay ?? string.Empty);
		return match.Success
			? (int.Parse(match.Groups["hours"].Value, CultureInfo.InvariantCulture) * BrusselsTime.MinutesPerHour) + int.Parse(match.Groups["minutes"].Value, CultureInfo.InvariantCulture)
			: null;
	}
	#endregion
}
