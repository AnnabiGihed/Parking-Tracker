using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.Cars.ValueObjects.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="MoveCarPlan"/>: which answers give a plan, no alert or "unknown", the kind of the alert,
///              and the alerts 30 minutes before seven paid days.
/// </summary>
public sealed class MoveCarPlanTests
{
	#region Static Instances
	/// <summary>
	/// Monday 16 November 2026, 06:00 in Brussels, three hours before the paid hours.
	/// </summary>
	private static readonly DateTimeOffset Early = RuleBuilder.At("2026-11-16T05:00:00Z");
	#endregion

	#region Outcome Tests
	/// <summary>
	/// Verifies that a covered, reserved or time-limited place needs no alert.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	[Theory]
	[InlineData(Verdict.Free)]
	[InlineData(Verdict.Reserved)]
	[InlineData(Verdict.TimeLimited)]
	public void From_NoAlertVerdict_ShouldNotBeNeeded(Verdict verdict)
	{
		MoveCarPlan.From(Decision(verdict), Early).Should().Be(MoveCarPlanning.NotNeeded);
	}

	/// <summary>
	/// Verifies that a free zone, which is "free now" without any start, needs no alert.
	/// </summary>
	[Fact]
	public void From_FreeZone_ShouldNotBeNeeded()
	{
		var decision = Decision(Verdict.FreeNow, RuleBuilder.Create(ZoneType.Free), Verdict.Pay);

		MoveCarPlan.From(decision, Early).Should().Be(MoveCarPlanning.NotNeeded);
	}

	/// <summary>
	/// Verifies that an answer that could not be checked, a paid answer without a rule (for example an expired card) and unreadable
	/// paid hours are "unknown".
	/// </summary>
	[Fact]
	public void From_RulesNotChecked_ShouldBeUnknown()
	{
		var zone = new ZoneReading(new ZoneSurface("1", "Rue Test", "Teststraat", "IXELLES", 1, null, new SurfaceShape([])), null, "down");

		MoveCarPlan.From(Decision(Verdict.CantVerify), Early).Should().Be(MoveCarPlanning.Unknown);
		MoveCarPlan.From(Decision(Verdict.Pay) with { TariffRule = null }, Early).Should().Be(MoveCarPlanning.Unknown);
		MoveCarPlan.From(Decision(Verdict.Pay) with { Zone = zone }, Early).Should().Be(MoveCarPlanning.Unknown);
		MoveCarPlan.From(Decision(Verdict.FreeNow), Early).Should().Be(MoveCarPlanning.Unknown);
	}

	/// <summary>
	/// Verifies the kind of the alert for each verdict of the paid hours, also when the answer is "free now".
	/// </summary>
	/// <param name="verdict">The verdict during paid hours.</param>
	/// <param name="type">The type of the zone.</param>
	/// <param name="kind">The expected kind.</param>
	[Theory]
	[InlineData(Verdict.Pay, ZoneType.Payable, MoveCarKind.Pay)]
	[InlineData(Verdict.ParkingDisc, ZoneType.Disk, MoveCarKind.Disc)]
	[InlineData(Verdict.CheckNumber, ZoneType.Payable, MoveCarKind.Check)]
	[InlineData(Verdict.CheckCard, ZoneType.Payable, MoveCarKind.Check)]
	[InlineData(Verdict.CheckSigns, ZoneType.Disk, MoveCarKind.Check)]
	public void From_PaidVerdict_ShouldPlanWithItsKind(Verdict verdict, ZoneType type, MoveCarKind kind)
	{
		var rule = RuleBuilder.Create(type);

		var now = MoveCarPlan.From(Decision(verdict, rule), Early);
		var later = MoveCarPlan.From(Decision(Verdict.FreeNow, rule, verdict), Early);

		now.Outcome.Should().Be(MoveCarPlanOutcome.Planned);
		now.Plan!.Kind.Should().Be(kind);
		later.Plan!.Kind.Should().Be(kind);
		later.Plan.Starts.Should().HaveCount(MoveCarPlan.PlannedStarts);
	}
	#endregion

	#region Reminder Tests
	/// <summary>
	/// Verifies that seven paid days get an alert 30 minutes before the start, with ids of its own and the trimmed street.
	/// </summary>
	[Fact]
	public void Reminders_BeforeTheFirstStart_ShouldWarnBeforeEachOfSevenDays()
	{
		var plan = MoveCarPlan.From(Decision(Verdict.Pay), Early).Plan!;

		var reminders = plan.Reminders(Early, " Rue Test ");

		reminders.Should().HaveCount(MoveCarPlan.PlannedStarts);
		reminders.Select(reminder => reminder.Id).Should().OnlyHaveUniqueItems()
			.And.OnlyContain(id => id >= MoveCarPlan.FirstId && id < MoveCarPlan.FirstId + MoveCarPlan.IdCount);
		reminders.Should().OnlyContain(reminder => reminder.At == reminder.Start.AddMinutes(-30) && reminder.Street == "Rue Test");
	}

	/// <summary>
	/// Verifies that the alert of a start closer than 30 minutes (or the minimum lead before it) is left out, and only that one.
	/// </summary>
	/// <param name="now">The moment of planning.</param>
	/// <param name="count">The number of alerts.</param>
	[Theory]
	[InlineData("2026-11-16T07:29:00Z", 7)]
	[InlineData("2026-11-16T07:29:56Z", 6)]
	[InlineData("2026-11-16T07:45:00Z", 6)]
	public void Reminders_LessThanHalfAnHourBefore_ShouldSkipThatDay(string now, int count)
	{
		var moment = RuleBuilder.At(now);
		var plan = MoveCarPlan.From(Decision(Verdict.Pay), moment).Plan!;

		plan.Reminders(moment).Should().HaveCount(count);
	}

	/// <summary>
	/// Verifies that a plan made a day later gives the starts it shares with the earlier plan the same ids.
	/// </summary>
	[Fact]
	public void Reminders_PlannedADayLater_ShouldKeepTheIdOfEachStart()
	{
		var later = Early.AddDays(1);

		var before = MoveCarPlan.From(Decision(Verdict.Pay), Early).Plan!.Reminders(Early).ToDictionary(reminder => reminder.Start, reminder => reminder.Id);
		var after = MoveCarPlan.From(Decision(Verdict.Pay), later).Plan!.Reminders(later);

		var shared = after.Where(reminder => before.ContainsKey(reminder.Start)).ToList();
		shared.Should().HaveCount(MoveCarPlan.PlannedStarts - 1);
		shared.Should().OnlyContain(reminder => before[reminder.Start] == reminder.Id);
	}

	/// <summary>
	/// Verifies that an alert is due from its moment (less the minimum lead) until the paid hours start, under the id it was planned with.
	/// </summary>
	/// <param name="now">The moment.</param>
	/// <param name="isDue">Whether the alert of that day is due.</param>
	[Theory]
	[InlineData("2026-11-16T07:29:00Z", false)]
	[InlineData("2026-11-16T07:29:56Z", true)]
	[InlineData("2026-11-16T07:45:00Z", true)]
	[InlineData("2026-11-16T08:00:00Z", false)]
	public void DueAlertId_AroundTheAlert_ShouldGiveTheIdOnlyBeforeTheStart(string now, bool isDue)
	{
		var moment = RuleBuilder.At(now);
		var planned = MoveCarPlan.From(Decision(Verdict.Pay), Early).Plan!.Reminders(Early)[0].Id;
		var plan = MoveCarPlan.From(Decision(Verdict.Pay), moment).Plan!;

		plan.DueAlertId(moment).Should().Be(isDue ? planned : null);
	}

	/// <summary>
	/// Verifies that the next start is the first one after a moment and that its alert is told as ahead or not.
	/// </summary>
	[Fact]
	public void NextStartAfter_AfterTheFirstStart_ShouldGiveTheSecond()
	{
		var plan = MoveCarPlan.From(Decision(Verdict.Pay), Early).Plan!;
		var first = plan.Starts[0];

		plan.NextStartAfter(first).Should().Be(plan.Starts[1]);
		plan.NextStartAfter(plan.Starts[^1]).Should().BeNull();
		MoveCarPlan.IsAlertAhead(first, Early).Should().BeTrue();
		MoveCarPlan.IsAlertAhead(first, first.AddMinutes(-20)).Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an answer for a rule, by default a rule of a paid zone.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="rule">The rule of the zone.</param>
	/// <param name="paidHoursVerdict">The verdict during paid hours.</param>
	/// <returns>The answer.</returns>
	private static SpotDecision Decision(Verdict verdict, ParkingRule? rule = null, Verdict? paidHoursVerdict = null)
	{
		return new SpotDecision(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable), [], rule ?? RuleBuilder.Create(), null, null, paidHoursVerdict);
	}
	#endregion
}
