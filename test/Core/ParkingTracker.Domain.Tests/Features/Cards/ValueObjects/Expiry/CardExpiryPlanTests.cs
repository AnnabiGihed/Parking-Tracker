using ParkingTracker.Domain.Features.Cards.ValueObjects.Expiry;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;

namespace ParkingTracker.Domain.Tests.Features.Cards.ValueObjects.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CardExpiryPlan"/>: which reminders are still ahead, at 10:00 in Brussels in winter and
///              in summer time, and which one is due.
/// </summary>
public sealed class CardExpiryPlanTests
{
	#region Static Instances
	/// <summary>
	/// A card whose last valid day is after the start of summer time 2027 (28 March), 30 and 7 days after winter days.
	/// </summary>
	private static readonly CardPeriod Card = new(null, new DateOnly(2027, 3, 31));
	#endregion

	#region Tests
	/// <summary>
	/// Verifies the three reminders, each at 10:00 in Brussels with the offset of its own day.
	/// </summary>
	[Fact]
	public void From_FarAhead_ShouldPlanThreeRemindersAtTenInBrussels()
	{
		var plan = CardExpiryPlan.From(Card, new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));

		plan.Reminders.Should().Equal(
			new CardExpiryReminder(4240, new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.FromHours(1)), new DateOnly(2027, 3, 31)),
			new CardExpiryReminder(4241, new DateTimeOffset(2027, 3, 24, 10, 0, 0, TimeSpan.FromHours(1)), new DateOnly(2027, 3, 31)),
			new CardExpiryReminder(4242, new DateTimeOffset(2027, 3, 31, 10, 0, 0, TimeSpan.FromHours(2)), new DateOnly(2027, 3, 31)));
		plan.DueId.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a card with 20 days left has no reminder of the month before.
	/// </summary>
	[Fact]
	public void From_TwentyDaysLeft_ShouldSkipTheMonthReminder()
	{
		var plan = CardExpiryPlan.From(Card, new DateTimeOffset(2027, 3, 11, 12, 0, 0, TimeSpan.Zero));

		plan.Reminders.Select(reminder => reminder.Id).Should().Equal(CardExpiryPlan.WeekBeforeId, CardExpiryPlan.LastDayId);
		plan.DueId.Should().BeNull();
	}

	/// <summary>
	/// Verifies both sides of 10:00 on the last valid day: ahead one second before, due from 10:00 on.
	/// </summary>
	/// <param name="secondsAfter">Seconds after 10:00 in Brussels.</param>
	/// <param name="ahead">Whether the reminder is still ahead.</param>
	[Theory]
	[InlineData(-1, true)]
	[InlineData(0, false)]
	[InlineData(3600, false)]
	public void From_AroundTheMoment_ShouldPlanOrBeDue(int secondsAfter, bool ahead)
	{
		var now = new DateTimeOffset(2027, 3, 31, 8, 0, 0, TimeSpan.Zero).AddSeconds(secondsAfter);

		var plan = CardExpiryPlan.From(Card, now);

		plan.Reminders.Should().HaveCount(ahead ? 1 : 0);
		plan.DueId.Should().Be(ahead ? null : CardExpiryPlan.LastDayId);
	}

	/// <summary>
	/// Verifies that an expired card, a card without an end date and no card give nothing.
	/// </summary>
	[Fact]
	public void From_NothingToRemind_ShouldBeEmpty()
	{
		var now = new DateTimeOffset(2027, 4, 1, 6, 0, 0, TimeSpan.Zero);

		foreach (var period in new[] { Card, new CardPeriod(new DateOnly(2027, 1, 1), null), null })
		{
			var plan = CardExpiryPlan.From(period, now);

			plan.Reminders.Should().BeEmpty();
			plan.DueId.Should().BeNull();
		}
	}

	/// <summary>
	/// Verifies that a mistyped end date at the start of the calendar does not fail.
	/// </summary>
	[Fact]
	public void From_EndDateAtTheStartOfTheCalendar_ShouldNotFail()
	{
		var plan = CardExpiryPlan.From(new CardPeriod(null, DateOnly.MinValue.AddDays(3)), new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));

		plan.Reminders.Should().BeEmpty();
	}
	#endregion
}
