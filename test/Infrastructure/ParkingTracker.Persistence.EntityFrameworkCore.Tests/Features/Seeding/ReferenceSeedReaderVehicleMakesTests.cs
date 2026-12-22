using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Seeding;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the vehicle makes seed (ADR-0042, ADR-0043), which replaced the embedded data file of the upstream project and the
///              list in the domain: it holds the curated makes in the order the screens show them (the 39 released makes and the makes the RDW register adds, ADR-0048), no code is ever renamed or removed
///              (the accounts store the codes), "other" is not in it because the phone adds it, no alias leads to two makes, and the
///              spellings of the proposal and of the Open EV Data brands resolve to the right code.
/// </summary>
public sealed class ReferenceSeedReaderVehicleMakesTests
{
	#region Static Instances
	/// <summary>
	/// Builders of campers and caravans that the RDW lists as makes of cars; they are not curated.
	/// </summary>
	private static readonly string[] CamperBuilders = ["HYMER", "ADRIA", "KNAUS", "CAPRON", "BUERSTNER", "POESSL", "WEINSBERG", "DETHLEFFS", "CHAUSSON", "CARTHAGO", "WESTFALIA", "RAPIDO", "DAF"];

	/// <summary>
	/// The codes that accounts may already store; a code is never renamed or removed, a new make is added with a new code.
	/// </summary>
	private static readonly string[] ReleasedCodes =
	[
		"abarth", "alfa-romeo", "audi", "bmw", "byd", "citroen", "cupra", "dacia", "ds", "fiat", "ford", "honda", "hyundai", "jaguar", "jeep", "kia",
		"land-rover", "lexus", "lynk-co", "mazda", "mercedes-benz", "mg", "mini", "mitsubishi", "nissan", "opel", "peugeot", "polestar", "porsche",
		"renault", "seat", "skoda", "smart", "subaru", "suzuki", "tesla", "toyota", "volkswagen", "volvo",
	];
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that the seed keeps every released code with its display name, in the released order, without "other", and that no code
	/// is listed twice.
	/// </summary>
	[Fact]
	public void ReadVehicleMakes_Seed_ShouldKeepEveryReleasedCodeInOrderWithoutOther()
	{
		var makes = ReferenceSeedReader.ReadVehicleMakes();

		makes.Select(make => make.Code).Where(code => ReleasedCodes.Contains(code, StringComparer.Ordinal)).Should().Equal(ReleasedCodes);
		makes.Select(make => make.Code).Should().OnlyHaveUniqueItems();
		makes.Select(make => make.Code).Should().NotContain("other");
		makes.Select(make => make.Code).Should().OnlyContain(code => !code.Any(char.IsUpper));
		makes.Single(make => string.Equals(make.Code, "citroen", StringComparison.Ordinal)).Name.Should().Be("Citroën");
		makes.Single(make => string.Equals(make.Code, "lynk-co", StringComparison.Ordinal)).Name.Should().Be("Lynk & Co");
	}

	/// <summary>
	/// Verifies that the seed loads into a resolver, which proves that no alias leads to two make codes, and that the spellings of the
	/// proposal and of the Open EV Data brands resolve.
	/// </summary>
	/// <param name="spelling">The spelling in a source.</param>
	/// <param name="expected">The expected make code.</param>
	[Theory]
	[InlineData("VW", "volkswagen")]
	[InlineData("Volkswagen", "volkswagen")]
	[InlineData("MERCEDES", "mercedes-benz")]
	[InlineData("MERCEDES AMG", "mercedes-benz")]
	[InlineData("Mercedes-Benz", "mercedes-benz")]
	[InlineData("OPEL VAUXHALL", "opel")]
	[InlineData("Opel / Vauxhall", "opel")]
	[InlineData("BMW I", "bmw")]
	[InlineData("Škoda", "skoda")]
	[InlineData("SKODA", "skoda")]
	[InlineData("Lynk & Co", "lynk-co")]
	[InlineData("LYNK CO", "lynk-co")]
	[InlineData("Citroën", "citroen")]
	[InlineData("CUPRA", "cupra")]
	[InlineData("Mini", "mini")]
	[InlineData("Alfa Romeo", "alfa-romeo")]
	[InlineData("JAGUAR CARS", "jaguar")]
	[InlineData("JAGUAR LAND ROVER", "jaguar")]
	[InlineData("LAND ROVER", "land-rover")]
	[InlineData("MICRO COMPACT CAR SMART", "smart")]
	[InlineData("FORD-CNG-TECHNIK", "ford")]
	[InlineData("AUTO UNION", "audi")]
	[InlineData("QUATTRO", "audi")]
	[InlineData("ROLLS ROYCE", "rolls-royce")]
	[InlineData("AUTOMOBILI LAMBORGHINI S.", "lamborghini")]
	[InlineData("N.S.U.", "nsu")]
	[InlineData("ASTON MARTIN", "aston-martin")]
	[InlineData("ALPINE-RENAULT", "alpine")]
	[InlineData("ROVER", "rover")]
	[InlineData("LYNK&CO", "lynk-co")]
	[InlineData("TESLA MOTORS", "tesla")]
	public void ReadVehicleMakes_Spelling_ShouldResolveToTheCode(string spelling, string expected)
	{
		var resolver = VehicleMakeResolver.Create(ReferenceSeedReader.ReadVehicleMakes());

		resolver.IsSuccess.Should().BeTrue(resolver.IsFailure ? resolver.Error.Message : string.Empty);
		resolver.Value.Resolve(spelling).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the RDW makes that the seed adds (ADR-0048) are there with a lower-case slug code, and that the builders of
	/// campers and caravans, which are not cars a driver registers as a car make, are not.
	/// </summary>
	[Fact]
	public void ReadVehicleMakes_Seed_ShouldListTheRdwMakesAndNoCamperBuilder()
	{
		var codes = ReferenceSeedReader.ReadVehicleMakes().Select(make => make.Code).ToList();

		codes.Should().Contain(["chevrolet", "daihatsu", "saab", "lancia", "leapmotor", "chrysler", "zeekr", "xpeng", "triumph", "rover", "jaecoo", "daewoo", "dodge", "ferrari", "cadillac", "maserati", "geely", "omoda", "bentley", "pontiac", "aston-martin", "vinfast", "nio", "alpine", "lincoln", "aiways", "dongfeng", "buick", "rolls-royce", "lotus", "lamborghini", "morris", "infiniti", "austin", "ssangyong", "trabant", "oldsmobile", "nsu"]);
		codes.Should().OnlyContain(code => VehicleMakeCodeFormat.IsValid(code));
		var resolver = VehicleMakeResolver.Create(ReferenceSeedReader.ReadVehicleMakes()).Value;
		CamperBuilders.Select(resolver.Resolve).Should().OnlyContain(code => code == null);
	}

	/// <summary>
	/// Verifies that a make that the seed does not list resolves to none.
	/// </summary>
	[Fact]
	public void ReadVehicleMakes_UnlistedMake_ShouldResolveToNone()
	{
		VehicleMakeResolver.Create(ReferenceSeedReader.ReadVehicleMakes()).Value.Resolve("Lightyear").Should().BeNull();
	}
	#endregion
}
