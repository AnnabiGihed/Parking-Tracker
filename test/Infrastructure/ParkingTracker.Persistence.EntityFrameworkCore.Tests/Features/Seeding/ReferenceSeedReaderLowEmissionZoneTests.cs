using System.Text.Json;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Seeding;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the low-emission zone seed: it holds the official table of passenger cars with the day it was read,
///              and a file that breaks a rule of its format is refused.
/// </summary>
public sealed class ReferenceSeedReaderLowEmissionZoneTests
{
	#region Failure Tests
	/// <summary>
	/// Verifies that rules that are empty, listed twice, contradictory or named with an unknown or numeric value are refused.
	/// </summary>
	/// <param name="rules">The content of the <c>rules</c> array.</param>
	[Theory]
	[InlineData("")]
	[InlineData("""{"fuelGroup":"Diesel","step":"Euro6","allowed":true,"lastAllowedDay":null},{"fuelGroup":"Diesel","step":"Euro6","allowed":false,"lastAllowedDay":null}""")]
	[InlineData("""{"fuelGroup":"Diesel","step":"Euro5","allowed":false,"lastAllowedDay":"2027-12-31"}""")]
	[InlineData("""{"fuelGroup":"Methanol","step":"Euro6","allowed":true,"lastAllowedDay":null}""")]
	[InlineData("""{"fuelGroup":"Diesel","step":"Euro7","allowed":true,"lastAllowedDay":null}""")]
	[InlineData("""{"fuelGroup":"1","step":"Euro6","allowed":true,"lastAllowedDay":null}""")]
	[InlineData("""{"fuelGroup":"Diesel","step":"6","allowed":true,"lastAllowedDay":null}""")]
	public void ToLowEmissionZoneRules_InvalidRules_ShouldThrow(string rules)
	{
		using var document = JsonDocument.Parse($$"""{"readOn":"2026-12-28","rules":[{{rules}}]}""");

		var convert = () => ReferenceSeedReader.ToLowEmissionZoneRules(document.RootElement);

		convert.Should().Throw<FormatException>();
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies every cell of the seed: the last allowed day of each fuel group and step, empty when not allowed.
	/// </summary>
	[Fact]
	public void ReadLowEmissionZoneRules_Seed_ShouldHoldTheOfficialTable()
	{
		var rows = ReferenceSeedReader.ReadLowEmissionZoneRules();

		rows.Should().OnlyContain(row => row.ReadOn == new DateOnly(2026, 12, 28));
		rows.Should().OnlyContain(row => row.Rule.Allowed == row.Rule.LastAllowedDay.HasValue);
		rows.Where(row => row.Rule.FuelGroup == LowEmissionFuelGroup.Diesel).Select(row => (row.Rule.Step, row.Rule.LastAllowedDay?.Year)).Should().Equal(
			(LowEmissionStep.Euro1, null), (LowEmissionStep.Euro2, null), (LowEmissionStep.Euro3, null), (LowEmissionStep.Euro4, null),
			(LowEmissionStep.Euro5, null), (LowEmissionStep.Euro6, 2027), (LowEmissionStep.Euro6d, 2029));
		rows.Where(row => row.Rule.FuelGroup == LowEmissionFuelGroup.Petrol).Select(row => (row.Rule.Step, row.Rule.LastAllowedDay?.Year)).Should().Equal(
			(LowEmissionStep.Euro1, null), (LowEmissionStep.Euro2, null), (LowEmissionStep.Euro3, 2027), (LowEmissionStep.Euro4, 2029),
			(LowEmissionStep.Euro5, 2029), (LowEmissionStep.Euro6, 2029), (LowEmissionStep.Euro6d, 2034));
		rows.Where(row => row.Rule.LastAllowedDay is not null).Should().OnlyContain(row => row.Rule.LastAllowedDay!.Value.Month == 12 && row.Rule.LastAllowedDay.Value.Day == 31);
	}
	#endregion
}
