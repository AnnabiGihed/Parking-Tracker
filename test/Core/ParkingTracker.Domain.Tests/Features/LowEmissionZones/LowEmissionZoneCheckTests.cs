using ParkingTracker.Domain.Features.LowEmissionZones.Services;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.LowEmissionZones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests of the low-emission zone check against the official table of passenger cars read on 2026-12-28: every cell, the
///              last day and the day after it, the hybrids, the unknowns, and the electric car that needs no rules.
/// </summary>
public sealed class LowEmissionZoneCheckTests
{
	#region Test Infrastructure
	/// <summary>
	/// The day the rules were read, which is also the day most tests ask about.
	/// </summary>
	private static readonly DateOnly Read = new(2026, 12, 28);

	/// <summary>
	/// The official table.
	/// </summary>
	private static readonly LowEmissionRules Rules = new(Read,
	[
		.. Group(LowEmissionFuelGroup.Diesel, null, null, null, null, null, 2027, 2029),
		.. Group(LowEmissionFuelGroup.Petrol, null, null, 2027, 2029, 2029, 2029, 2034),
	]);

	/// <summary>
	/// Builds the rows of one fuel group from the last year of each step.
	/// </summary>
	/// <param name="group">The group.</param>
	/// <param name="years">The last year of Euro 1 to Euro 6 and Euro 6d; <see langword="null"/> when not allowed.</param>
	/// <returns>The rows.</returns>
	private static IEnumerable<LowEmissionRule> Group(LowEmissionFuelGroup group, params int?[] years)
	{
		return years.Select((year, index) => new LowEmissionRule(group, (LowEmissionStep)(index + 1), year is not null, year is { } last ? new DateOnly(last, 12, 31) : null));
	}

	/// <summary>
	/// Decides over the official table.
	/// </summary>
	/// <param name="fuel">The fuel.</param>
	/// <param name="euro">The standard.</param>
	/// <param name="day">The day.</param>
	/// <returns>The answer.</returns>
	private static LowEmissionAccess Decide(FuelType fuel, EuroNorm euro, DateOnly day) => LowEmissionZoneCheck.Decide(fuel, euro, Rules, day);
	#endregion

	#region Table Tests
	/// <summary>
	/// Verifies each cell of the standards that have one step: allowed up to and including its last day, not allowed after it.
	/// </summary>
	/// <param name="fuel">The fuel.</param>
	/// <param name="euro">The standard.</param>
	/// <param name="lastYear">The last allowed year, or zero when not allowed today.</param>
	[Theory]
	[InlineData(FuelType.Diesel, EuroNorm.Euro1, 0)]
	[InlineData(FuelType.Diesel, EuroNorm.Euro2, 0)]
	[InlineData(FuelType.Diesel, EuroNorm.Euro3, 0)]
	[InlineData(FuelType.Diesel, EuroNorm.Euro4, 0)]
	[InlineData(FuelType.Diesel, EuroNorm.Euro5, 0)]
	[InlineData(FuelType.Petrol, EuroNorm.Euro1, 0)]
	[InlineData(FuelType.Petrol, EuroNorm.Euro2, 0)]
	[InlineData(FuelType.Petrol, EuroNorm.Euro3, 2027)]
	[InlineData(FuelType.Petrol, EuroNorm.Euro4, 2029)]
	[InlineData(FuelType.Petrol, EuroNorm.Euro5, 2029)]
	[InlineData(FuelType.Gas, EuroNorm.Euro3, 2027)]
	[InlineData(FuelType.FlexFuel, EuroNorm.Euro4, 2029)]
	public void Decide_OneStep_ShouldFollowTheTableAndItsLastDay(FuelType fuel, EuroNorm euro, int lastYear)
	{
		if (lastYear == 0)
		{
			Decide(fuel, euro, Read).Should().Be(new LowEmissionAccess(LowEmissionOutcome.NotAllowed, null, Read));
			return;
		}

		var last = new DateOnly(lastYear, 12, 31);

		Decide(fuel, euro, last).Should().Be(new LowEmissionAccess(LowEmissionOutcome.Allowed, last, Read));
		Decide(fuel, euro, last.AddDays(1)).Outcome.Should().Be(LowEmissionOutcome.NotAllowed);
	}

	/// <summary>
	/// Verifies Euro 6, which has two steps: allowed until the earlier last day, then depends, then not allowed.
	/// </summary>
	/// <param name="fuel">The fuel.</param>
	/// <param name="firstYear">The last year of Euro 6.</param>
	/// <param name="secondYear">The last year of Euro 6d.</param>
	[Theory]
	[InlineData(FuelType.Diesel, 2027, 2029)]
	[InlineData(FuelType.Petrol, 2029, 2034)]
	public void Decide_Euro6_ShouldBeAllowedThenDependThenBeRefused(FuelType fuel, int firstYear, int secondYear)
	{
		var first = new DateOnly(firstYear, 12, 31);
		var second = new DateOnly(secondYear, 12, 31);

		Decide(fuel, EuroNorm.Euro6, first).Should().Be(new LowEmissionAccess(LowEmissionOutcome.Allowed, first, Read));
		Decide(fuel, EuroNorm.Euro6, first.AddDays(1)).Outcome.Should().Be(LowEmissionOutcome.Depends);
		Decide(fuel, EuroNorm.Euro6, second).Outcome.Should().Be(LowEmissionOutcome.Depends);
		Decide(fuel, EuroNorm.Euro6, second.AddDays(1)).Outcome.Should().Be(LowEmissionOutcome.NotAllowed);
	}
	#endregion

	#region Hybrid And Unknown Tests
	/// <summary>
	/// Verifies that a hybrid is checked as both fuels.
	/// </summary>
	/// <param name="fuel">The hybrid.</param>
	/// <param name="euro">The standard.</param>
	/// <param name="expected">The expected outcome today.</param>
	[Theory]
	[InlineData(FuelType.Hybrid, EuroNorm.Euro2, LowEmissionOutcome.NotAllowed)]
	[InlineData(FuelType.Hybrid, EuroNorm.Euro5, LowEmissionOutcome.Depends)]
	[InlineData(FuelType.PlugInHybrid, EuroNorm.Euro3, LowEmissionOutcome.Depends)]
	[InlineData(FuelType.PlugInHybrid, EuroNorm.Euro6, LowEmissionOutcome.Allowed)]
	public void Decide_Hybrid_ShouldCheckBothFuels(FuelType fuel, EuroNorm euro, LowEmissionOutcome expected)
	{
		Decide(fuel, euro, Read).Outcome.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a Euro 6 hybrid is certain only until the earliest last day of all its candidates.
	/// </summary>
	[Fact]
	public void Decide_Euro6Hybrid_ShouldGiveTheEarliestLastDay()
	{
		Decide(FuelType.Hybrid, EuroNorm.Euro6, Read).Until.Should().Be(new DateOnly(2027, 12, 31));
	}

	/// <summary>
	/// Verifies that electric and hydrogen cars are allowed without rules and without a standard.
	/// </summary>
	/// <param name="fuel">The fuel.</param>
	[Theory]
	[InlineData(FuelType.Electric)]
	[InlineData(FuelType.Hydrogen)]
	public void Decide_ElectricOrHydrogen_ShouldBeAllowedWithoutRules(FuelType fuel)
	{
		LowEmissionZoneCheck.Decide(fuel, EuroNorm.Unknown, null, Read).Should().Be(new LowEmissionAccess(LowEmissionOutcome.Allowed, null, null));
	}

	/// <summary>
	/// Verifies that an unknown standard, missing rules and a missing row all give "cannot tell".
	/// </summary>
	[Fact]
	public void Decide_WithSomethingMissing_ShouldNotTell()
	{
		var withoutEuro6d = new LowEmissionRules(Read, [.. Rules.Rules.Where(rule => rule.Step != LowEmissionStep.Euro6d)]);

		Decide(FuelType.Diesel, EuroNorm.Unknown, Read).Outcome.Should().Be(LowEmissionOutcome.CannotTell);
		LowEmissionZoneCheck.Decide(FuelType.Diesel, EuroNorm.Euro6, null, Read).Should().Be(new LowEmissionAccess(LowEmissionOutcome.CannotTell, null, null));
		LowEmissionZoneCheck.Decide(FuelType.Diesel, EuroNorm.Euro6, withoutEuro6d, Read).Outcome.Should().Be(LowEmissionOutcome.CannotTell);
		LowEmissionZoneCheck.Decide((FuelType)99, EuroNorm.Euro6, Rules, Read).Outcome.Should().Be(LowEmissionOutcome.CannotTell);
	}

	/// <summary>
	/// Verifies that a step allowed with no end is allowed with no day.
	/// </summary>
	[Fact]
	public void Decide_AllowedWithoutEnd_ShouldGiveNoDay()
	{
		var open = new LowEmissionRules(Read, [new LowEmissionRule(LowEmissionFuelGroup.Petrol, LowEmissionStep.Euro5, true, null)]);

		LowEmissionZoneCheck.Decide(FuelType.Petrol, EuroNorm.Euro5, open, new DateOnly(2099, 1, 1)).Should().Be(new LowEmissionAccess(LowEmissionOutcome.Allowed, null, Read));
	}
	#endregion
}
