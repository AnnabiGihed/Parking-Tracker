using ParkingTracker.Backend.Application.Features.Administration.Commands.ChangeAreaSchedule;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Backend.Application.Tests.Features.Administration;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="CronScheduleRule"/> and for its use in <see cref="ChangeAreaScheduleCommandValidator"/>: the seeded
///              schedules and ordinary ones pass; a shape Hangfire would refuse, a name, a sixth field or a run closer than five
///              minutes fails with a clear message.
/// </summary>
public sealed class CronScheduleRuleTests
{
	#region Tests
	/// <summary>
	/// Verifies that the seeded schedules and ordinary expressions are accepted.
	/// </summary>
	/// <param name="cron">The expression.</param>
	[Theory]
	[InlineData("30 2 * * *")]
	[InlineData("45 2 * * *")]
	[InlineData("10 * * * *")]
	[InlineData("20 */6 * * *")]
	[InlineData("10 5 * * *")]
	[InlineData("*/5 * * * *")]
	[InlineData("0 9-17 * * 1-5")]
	[InlineData("0,30 8-18/2 1-15 1,6 0-7")]
	[InlineData("5-45/10 * * * *")]
	public void IsValid_WithAnAcceptedExpression_ShouldPass(string cron)
	{
		CronScheduleRule.IsValid(cron, out var problem).Should().BeTrue();
		problem.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a refused expression fails with a message.
	/// </summary>
	/// <param name="cron">The expression.</param>
	[Theory]
	[InlineData("* * * * *")]
	[InlineData("*/2 * * * *")]
	[InlineData("*/7 * * * *")]
	[InlineData("0,3 * * * *")]
	[InlineData("0,58 * * * *")]
	[InlineData("99 * * * *")]
	[InlineData("0 99 * * *")]
	[InlineData("0 0 0 * *")]
	[InlineData("0 0 * 13 *")]
	[InlineData("0 0 * * 8")]
	[InlineData("a b c d e")]
	[InlineData("0 0 * JAN *")]
	[InlineData("0 0 * * MON")]
	[InlineData("0 0 ? * *")]
	[InlineData("0 0 L * *")]
	[InlineData("0 0 * * 1#2")]
	[InlineData("30-10 * * * *")]
	[InlineData("*/0 * * * *")]
	[InlineData("5/10 * * * *")]
	[InlineData("0 0 * * * *")]
	[InlineData("0 0 * *")]
	[InlineData("")]
	public void IsValid_WithARefusedExpression_ShouldFailWithAMessage(string cron)
	{
		CronScheduleRule.IsValid(cron, out var problem).Should().BeFalse();
		problem.Should().NotBeNullOrWhiteSpace();
	}

	/// <summary>
	/// Verifies that the validator reports the rule's message and accepts a valid schedule.
	/// </summary>
	[Fact]
	public void Validator_ShouldRejectARefusedCronWithTheRuleMessage()
	{
		var validator = new ChangeAreaScheduleCommandValidator();

		var bad = validator.Validate(new ChangeAreaScheduleCommand("region", RefreshJob.Daily, "*/2 * * * *", true));
		var good = validator.Validate(new ChangeAreaScheduleCommand("region", RefreshJob.Daily, "30 2 * * *", true));

		bad.IsValid.Should().BeFalse();
		bad.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("more often");
		good.IsValid.Should().BeTrue();
	}
	#endregion
}
