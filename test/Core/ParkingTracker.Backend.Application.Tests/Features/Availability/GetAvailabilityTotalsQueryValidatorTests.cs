using ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailabilityTotals;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="GetAvailabilityTotalsQueryValidator"/>: a period of 1 to 30 days is accepted, and 0 and 31 are refused.
/// </summary>
public sealed class GetAvailabilityTotalsQueryValidatorTests
{
	#region Tests
	/// <summary>
	/// Verifies the edges of the period.
	/// </summary>
	/// <param name="days">The days asked.</param>
	/// <param name="valid">Whether the period is accepted.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(30, true)]
	[InlineData(31, false)]
	[InlineData(-1, false)]
	public void Validate_Days_ShouldAcceptOneToThirty(int days, bool valid)
	{
		new GetAvailabilityTotalsQueryValidator().Validate(new GetAvailabilityTotalsQuery(days)).IsValid.Should().Be(valid);
	}
	#endregion
}
