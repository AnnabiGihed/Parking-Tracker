using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Domain.Features.Cards.ValueObjects.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The reminders that the residents' card expires: 30 days before its last valid day, 7 days before, and on the
///              last valid day itself, each at 10:00 in Brussels. It lives in memory only; the phone keeps the alarms.
/// </summary>
/// <param name="Reminders">The reminders still ahead, earliest first; empty without a card or an end date.</param>
/// <param name="DueId">The id of the reminder of today whose moment has passed, which the phone may still deliver late; otherwise <see langword="null"/>.</param>
public sealed record CardExpiryPlan(IReadOnlyList<CardExpiryReminder> Reminders, int? DueId)
{
	#region Constants
	/// <summary>
	/// The id of the reminder 30 days before the last valid day. The ids travel in Android intents, so they stay as they are.
	/// </summary>
	public const int MonthBeforeId = 4240;

	/// <summary>
	/// The id of the reminder 7 days before the last valid day.
	/// </summary>
	public const int WeekBeforeId = 4241;

	/// <summary>
	/// The id of the reminder on the last valid day.
	/// </summary>
	public const int LastDayId = 4242;

	/// <summary>
	/// The time of day of every reminder in Brussels, as minutes since midnight (10:00).
	/// </summary>
	private const int ReminderMinuteOfDay = 10 * BrusselsTime.MinutesPerHour;
	#endregion

	#region Static Instances
	/// <summary>
	/// The id of each reminder and how many days before the last valid day it comes.
	/// </summary>
	private static readonly (int Id, int DaysBefore)[] Schedule = [(MonthBeforeId, 30), (WeekBeforeId, 7), (LastDayId, 0)];
	#endregion

	#region Factory Methods
	/// <summary>
	/// Plans the reminders of a card.
	/// </summary>
	/// <param name="period">The validity dates of the card, or <see langword="null"/> when no card is saved.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>The plan; without reminders when there is no card, no end date or no moment left.</returns>
	public static CardExpiryPlan From(CardPeriod? period, DateTimeOffset now)
	{
		if (period?.ValidTo is not { } validTo)
		{
			return new CardExpiryPlan([], null);
		}

		var today = BrusselsTime.At(now).Date;
		var reminders = new List<CardExpiryReminder>(Schedule.Length);
		int? dueId = null;
		foreach (var (id, daysBefore) in Schedule)
		{
			// A day before the first day of the calendar cannot be written; only a mistyped date gets there.
			if (validTo.DayNumber < daysBefore)
			{
				continue;
			}

			var day = validTo.AddDays(-daysBefore);
			var at = BrusselsTime.InstantOf(day, ReminderMinuteOfDay);
			if (at > now)
			{
				reminders.Add(new CardExpiryReminder(id, at, validTo));
			}
			else if (day == today)
			{
				dueId = id;
			}
		}

		return new CardExpiryPlan(reminders, dueId);
	}
	#endregion
}
