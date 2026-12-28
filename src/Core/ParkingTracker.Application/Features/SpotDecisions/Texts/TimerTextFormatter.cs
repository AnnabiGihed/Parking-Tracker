using System.Globalization;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.Application.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the reminders of the parking timer in the language of the user from the <c>TimerTexts</c> files: the sentence of
///              the reminder kind and, when the street is known, the street after it. The reminders are written when they are scheduled,
///              so a change of language re-plans them.
/// </summary>
public static class TimerTextFormatter
{
	#region Public Methods
	/// <summary>
	/// Writes the text of a reminder.
	/// </summary>
	/// <param name="reminder">The reminder.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The sentence, followed by the street when it is known.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Body(TimerReminder reminder, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(reminder);
		return Body(reminder.Kind, (int)reminder.TimeLeft.TotalMinutes, reminder.Street, culture);
	}

	/// <summary>
	/// Writes the text of a reminder kind.
	/// </summary>
	/// <param name="kind">Which reminder it is.</param>
	/// <param name="minutesLeft">The minutes left, for <see cref="ReminderKind.Warning"/>.</param>
	/// <param name="street">Where the car stands, or empty.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The sentence, followed by the street when it is known.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string Body(ReminderKind kind, int minutesLeft, string street, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(street);
		ArgumentNullException.ThrowIfNull(culture);
		var sentence = string.Format(culture, Text(kind.ToString(), culture), minutesLeft);
		return string.IsNullOrWhiteSpace(street) ? sentence : string.Format(culture, Text("WithStreet", culture), sentence, street.Trim());
	}

	/// <summary>
	/// Writes the reminders of a plan, ready to be scheduled as alarms.
	/// </summary>
	/// <param name="reminders">The reminders of <see cref="ParkingTimer.Plan(DateTimeOffset, string)"/>.</param>
	/// <param name="culture">The language to write in.</param>
	/// <param name="carParkedAt">When the car of the timer was parked, or <see langword="null"/> when the server does not hold that car.</param>
	/// <returns>The alarms, in the order of the reminders.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<ReminderAlarm> Alarms(IReadOnlyList<TimerReminder> reminders, CultureInfo culture, DateTimeOffset? carParkedAt = null)
	{
		ArgumentNullException.ThrowIfNull(reminders);
		return reminders.Select(reminder => new ReminderAlarm(reminder.Id, reminder.At, Body(reminder, culture), CarParkedAt: carParkedAt)).ToList();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads a text of the <c>TimerTexts</c> files.
	/// </summary>
	/// <param name="key">The key of the text.</param>
	/// <param name="culture">The language to read.</param>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidOperationException">The key has no text.</exception>
	private static string Text(string key, CultureInfo culture)
	{
		return TimerTexts.ResourceManager.GetString(key, culture) ?? throw new InvalidOperationException($"The timer texts have no entry '{key}'.");
	}
	#endregion
}
