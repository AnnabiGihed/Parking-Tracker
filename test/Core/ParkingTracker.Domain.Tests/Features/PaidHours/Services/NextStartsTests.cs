using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;
using PaidHoursCalculator = ParkingTracker.Domain.Features.PaidHours.Services.PaidHours;

namespace ParkingTracker.Domain.Tests.Features.PaidHours.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PaidHoursCalculator.NextStarts"/>: exact starts in Brussels time over weekends,
///              holidays and the changes of the clocks, and no start for rules without paid hours.
/// </summary>
public sealed class NextStartsTests
{
	#region Static Instances
	/// <summary>
	/// Every day of the week.
	/// </summary>
	private static readonly HashSet<DayOfWeek> EveryDay = [.. Enum.GetValues<DayOfWeek>()];
	#endregion

	#region Start Tests
	/// <summary>
	/// Verifies that a day that is not paid is skipped and that the starts carry the winter offset.
	/// </summary>
	[Fact]
	public void NextStarts_FromSaturdayAfternoon_ShouldSkipSunday()
	{
		var starts = PaidHoursCalculator.NextStarts(RuleBuilder.Create(), RuleBuilder.At("2026-11-14T12:00:00Z"), 2);

		starts.Should().Equal(RuleBuilder.At("2026-11-16T09:00:00+01:00"), RuleBuilder.At("2026-11-17T09:00:00+01:00"));
		starts[0].Offset.Should().Be(TimeSpan.FromHours(1));
	}

	/// <summary>
	/// Verifies that the start of the same day is found while it is still ahead, and not once it is reached.
	/// </summary>
	/// <param name="now">The moment asked from.</param>
	/// <param name="expected">The first start.</param>
	[Theory]
	[InlineData("2026-11-16T07:59:00Z", "2026-11-16T09:00:00+01:00")]
	[InlineData("2026-11-16T08:00:00Z", "2026-11-17T09:00:00+01:00")]
	public void NextStarts_AroundTheStart_ShouldOnlyGiveStartsStrictlyAfter(string now, string expected)
	{
		PaidHoursCalculator.NextStarts(RuleBuilder.Create(), RuleBuilder.At(now), 1).Should().Equal(RuleBuilder.At(expected));
	}

	/// <summary>
	/// Verifies that a public holiday is skipped unless the rule applies on holidays.
	/// </summary>
	/// <param name="paidOnHolidays">Whether the rule applies on holidays.</param>
	/// <param name="expected">The first start after 10 November 2026.</param>
	[Theory]
	[InlineData(false, "2026-11-12T09:00:00+01:00")]
	[InlineData(true, "2026-11-11T09:00:00+01:00")]
	public void NextStarts_BeforeAHoliday_ShouldFollowTheRule(bool paidOnHolidays, string expected)
	{
		var rule = RuleBuilder.Create(paidOnHolidays: paidOnHolidays);

		PaidHoursCalculator.NextStarts(rule, RuleBuilder.At("2026-11-10T12:00:00Z"), 1).Should().Equal(RuleBuilder.At(expected));
	}

	/// <summary>
	/// Verifies that each start has the offset of its own day when the clocks change.
	/// </summary>
	/// <param name="now">The moment asked from.</param>
	/// <param name="first">The first start.</param>
	/// <param name="second">The second start.</param>
	/// <param name="secondOffsetHours">The offset of the second start in hours.</param>
	[Theory]
	[InlineData("2026-10-23T12:00:00Z", "2026-10-24T09:00:00+02:00", "2026-10-25T09:00:00+01:00", 1)]
	[InlineData("2026-03-27T12:00:00Z", "2026-03-28T09:00:00+01:00", "2026-03-29T09:00:00+02:00", 2)]
	public void NextStarts_OverAClockChange_ShouldUseTheOffsetOfTheDay(string now, string first, string second, int secondOffsetHours)
	{
		var starts = PaidHoursCalculator.NextStarts(RuleBuilder.Create(paidDays: EveryDay), RuleBuilder.At(now), 2);

		starts.Should().Equal(RuleBuilder.At(first), RuleBuilder.At(second));
		starts[1].Offset.Should().Be(TimeSpan.FromHours(secondOffsetHours));
	}

	/// <summary>
	/// Verifies that a start that the clocks skip is moved one hour later.
	/// </summary>
	[Fact]
	public void NextStarts_StartInTheSkippedHour_ShouldBeOneHourLater()
	{
		var rule = RuleBuilder.Create(paidDays: EveryDay, start: "02:30");

		var starts = PaidHoursCalculator.NextStarts(rule, RuleBuilder.At("2026-03-28T12:00:00Z"), 1);

		starts.Should().Equal(RuleBuilder.At("2026-03-29T03:30:00+02:00"));
	}

	/// <summary>
	/// Verifies that seven starts are found when one weekday only is paid, also when holidays fall on that weekday.
	/// </summary>
	[Fact]
	public void NextStarts_OneWeekdayPaid_ShouldFindAllStartsAndSkipHolidays()
	{
		var rule = RuleBuilder.Create(paidDays: new HashSet<DayOfWeek> { DayOfWeek.Monday });

		var starts = PaidHoursCalculator.NextStarts(rule, RuleBuilder.At("2026-03-31T12:00:00Z"), 7);

		starts.Should().HaveCount(7).And.OnlyContain(start => start.DayOfWeek == DayOfWeek.Monday);
		starts.Select(start => DateOnly.FromDateTime(start.DateTime)).Should().NotContain(new DateOnly(2026, 4, 6)).And.NotContain(new DateOnly(2026, 5, 25));
	}

	/// <summary>
	/// Verifies that a free zone, a rule without a start hour, a rule without paid days and no rule give no start.
	/// </summary>
	[Fact]
	public void NextStarts_WithoutPaidHours_ShouldBeEmpty()
	{
		var now = RuleBuilder.At("2026-11-16T06:00:00Z");

		PaidHoursCalculator.NextStarts(null, now, 7).Should().BeEmpty();
		PaidHoursCalculator.NextStarts(RuleBuilder.Create(ZoneType.Free), now, 7).Should().BeEmpty();
		PaidHoursCalculator.NextStarts(RuleBuilder.Create(start: null), now, 7).Should().BeEmpty();
		PaidHoursCalculator.NextStarts(RuleBuilder.Create(paidDays: new HashSet<DayOfWeek>()), now, 7).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a negative count is refused.
	/// </summary>
	[Fact]
	public void NextStarts_NegativeCount_ShouldThrow()
	{
		var act = () => PaidHoursCalculator.NextStarts(RuleBuilder.Create(), RuleBuilder.At("2026-11-16T06:00:00Z"), -1);

		act.Should().Throw<ArgumentOutOfRangeException>();
	}
	#endregion
}
