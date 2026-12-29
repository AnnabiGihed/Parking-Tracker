using System.Globalization;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Application.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the "move your car" alerts and the line of the Car tab in the language of the user from the
///              <c>MoveCarTexts</c> files. Every time is written on the clocks of Brussels, where the car stands.
/// </summary>
public static class MoveCarTextFormatter
{
	#region Public Methods
	/// <summary>
	/// Writes the title of the alert.
	/// </summary>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The title.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Title(CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return Text("Title", culture);
	}

	/// <summary>
	/// Writes the text of an alert.
	/// </summary>
	/// <param name="reminder">The alert.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The sentence, followed by the street when it is known.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Body(MoveCarReminder reminder, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(reminder);
		ArgumentNullException.ThrowIfNull(culture);
		var sentence = string.Format(culture, Text(reminder.Kind.ToString(), culture), Time(reminder.Start));
		return string.IsNullOrWhiteSpace(reminder.Street) ? sentence : string.Format(culture, Text("WithStreet", culture), sentence, reminder.Street);
	}

	/// <summary>
	/// Writes the alerts of a plan, ready to be scheduled as alarms.
	/// </summary>
	/// <param name="reminders">The alerts of <see cref="MoveCarPlan.Reminders(DateTimeOffset, string)"/>.</param>
	/// <param name="culture">The language to write in.</param>
	/// <param name="carParkedAt">When the car of the alerts was parked, or <see langword="null"/> when the server does not hold that car.</param>
	/// <returns>The alarms, in the order of the alerts.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<ReminderAlarm> Alarms(IReadOnlyList<MoveCarReminder> reminders, CultureInfo culture, DateTimeOffset? carParkedAt = null)
	{
		ArgumentNullException.ThrowIfNull(reminders);
		return reminders.Select(reminder => new ReminderAlarm(reminder.Id, reminder.At, Body(reminder, culture), ReminderGroup.PaidHours, carParkedAt)).ToList();
	}

	/// <summary>
	/// Writes the line of the Car tab: when the paid hours start and, when the app can keep that promise, when it warns.
	/// </summary>
	/// <param name="start">When the paid hours start.</param>
	/// <param name="warns">Whether an alert will come before the start; the second sentence is left out otherwise.</param>
	/// <param name="now">The current moment, which tells "today" and "tomorrow".</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The line; the alert names its own day when it is not the day of the start.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Line(DateTimeOffset start, bool warns, DateTimeOffset now, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		var line = string.Format(culture, Text("Starts", culture), Day(start, now, culture), Time(start));
		if (!warns)
		{
			return line;
		}

		var alert = start - MoveCarPlan.WarnBefore;
		var warning = BrusselsTime.At(alert).Date == BrusselsTime.At(start).Date
			? string.Format(culture, Text("WarnAt", culture), Time(alert))
			: string.Format(culture, Text("WarnOn", culture), Day(alert, now, culture), Time(alert));
		return $"{line} {warning}";
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes the time of day in Brussels.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <returns>The time as <c>HH:mm</c>.</returns>
	private static string Time(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, BrusselsTime.Zone).ToString("HH:mm", CultureInfo.InvariantCulture);

	/// <summary>
	/// Names the day of a moment in Brussels: today, tomorrow or the weekday.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <param name="now">The current moment.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The name of the day.</returns>
	private static string Day(DateTimeOffset moment, DateTimeOffset now, CultureInfo culture)
	{
		var date = BrusselsTime.At(moment).Date;
		return (date.DayNumber - BrusselsTime.At(now).Date.DayNumber) switch
		{
			0 => Text("Today", culture),
			1 => Text("Tomorrow", culture),
			_ => DecisionTextLookup.Get(string.Create(CultureInfo.InvariantCulture, $"DayFull_{(int)date.DayOfWeek}"), culture),
		};
	}

	/// <summary>
	/// Reads a text of the <c>MoveCarTexts</c> files.
	/// </summary>
	/// <param name="key">The key of the text.</param>
	/// <param name="culture">The language to read.</param>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidOperationException">The key has no text.</exception>
	private static string Text(string key, CultureInfo culture)
	{
		return MoveCarTexts.ResourceManager.GetString(key, culture) ?? throw new InvalidOperationException($"The move-your-car texts have no entry '{key}'.");
	}
	#endregion
}
