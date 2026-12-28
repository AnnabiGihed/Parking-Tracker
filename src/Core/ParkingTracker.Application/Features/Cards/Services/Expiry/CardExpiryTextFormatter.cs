using System.Globalization;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Expiry;

namespace ParkingTracker.Application.Features.Cards.Services.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the card expiry reminders in the language of the user from the <c>CardExpiryTexts</c> files. The texts
///              carry no card number, plate or sector, because they show as notifications.
/// </summary>
public static class CardExpiryTextFormatter
{
	#region Public Methods
	/// <summary>
	/// Writes the title of a reminder.
	/// </summary>
	/// <param name="id">The id of the reminder; <see cref="CardExpiryPlan.LastDayId"/> says that the card expires today.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The title.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Title(int id, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return Text(id == CardExpiryPlan.LastDayId ? "TitleToday" : "Title", culture);
	}

	/// <summary>
	/// Writes the text of a reminder.
	/// </summary>
	/// <param name="validTo">The last valid day of the card.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The text, with the day in the long date form of the language.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	public static string Body(DateOnly validTo, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);
		return string.Format(culture, Text("Body", culture), validTo.ToString("D", culture));
	}

	/// <summary>
	/// Writes the reminders of a plan, ready to be scheduled as alarms.
	/// </summary>
	/// <param name="reminders">The reminders of a <see cref="CardExpiryPlan"/>.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The alarms, in the order of the reminders.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IReadOnlyList<ReminderAlarm> Alarms(IReadOnlyList<CardExpiryReminder> reminders, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(reminders);
		return reminders.Select(reminder => new ReminderAlarm(reminder.Id, reminder.At, Body(reminder.ValidTo, culture), ReminderGroup.CardExpiry)).ToList();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads a text of the <c>CardExpiryTexts</c> files.
	/// </summary>
	/// <param name="key">The key of the text.</param>
	/// <param name="culture">The language to read.</param>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidOperationException">The key has no text.</exception>
	private static string Text(string key, CultureInfo culture)
	{
		return CardExpiryTexts.ResourceManager.GetString(key, culture) ?? throw new InvalidOperationException($"The card expiry texts have no entry '{key}'.");
	}
	#endregion
}
