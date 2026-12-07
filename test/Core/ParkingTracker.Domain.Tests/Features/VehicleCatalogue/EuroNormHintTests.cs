using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="EuroNormHint"/>: every row of the table of the proposal and the edges between the rows.
/// </summary>
public sealed class EuroNormHintTests
{
	#region Hint Tests
	/// <summary>
	/// Verifies the hint for each first registration year, at the edges of every row of the table.
	/// </summary>
	/// <param name="year">The first registration year.</param>
	/// <param name="expected">The expected hint.</param>
	[Theory]
	[InlineData(2026, EuroNorm.Euro6)]
	[InlineData(2016, EuroNorm.Euro6)]
	[InlineData(2015, EuroNorm.Unknown)]
	[InlineData(2014, EuroNorm.Euro5)]
	[InlineData(2011, EuroNorm.Euro5)]
	[InlineData(2010, EuroNorm.Unknown)]
	[InlineData(1990, EuroNorm.Unknown)]
	public void ForFirstRegistrationYear_Year_ShouldFollowTheTable(int year, EuroNorm expected)
	{
		EuroNormHint.ForFirstRegistrationYear(year).Should().Be(expected);
	}
	#endregion
}
