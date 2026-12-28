using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;
using PaidHoursCalculator = ParkingTracker.Domain.Features.PaidHours.Services.PaidHours;

namespace ParkingTracker.Domain.Tests.Features.PaidHours.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PaidHoursCalculator.NextEnd"/>: the next end of the paid hours in Brussels time.
/// </summary>
public sealed class NextEndTests
{
	#region End Tests
	/// <summary>
	/// Verifies the end of the same day while it is ahead, and of the next paid day after it.
	/// </summary>
	/// <param name="now">The moment asked from.</param>
	/// <param name="expected">The end.</param>
	[Theory]
	[InlineData("2026-11-16T10:00:00Z", "2026-11-16T21:00:00+01:00")]
	[InlineData("2026-11-16T20:00:00Z", "2026-11-17T21:00:00+01:00")]
	[InlineData("2026-11-14T21:00:00Z", "2026-11-16T21:00:00+01:00")]
	public void NextEnd_ShouldGiveTheNextEndOnAPaidDay(string now, string expected)
	{
		PaidHoursCalculator.NextEnd(RuleBuilder.Create(), RuleBuilder.At(now)).Should().Be(RuleBuilder.At(expected));
	}

	/// <summary>
	/// Verifies that a rule without hours, a free zone and no rule give nothing.
	/// </summary>
	[Fact]
	public void NextEnd_WithoutPaidHours_ShouldGiveNothing()
	{
		var now = RuleBuilder.At("2026-11-16T10:00:00Z");

		PaidHoursCalculator.NextEnd(null, now).Should().BeNull();
		PaidHoursCalculator.NextEnd(RuleBuilder.Create(end: null), now).Should().BeNull();
		PaidHoursCalculator.NextEnd(RuleBuilder.Create(ZoneType.Free), now).Should().BeNull();
	}
	#endregion
}
