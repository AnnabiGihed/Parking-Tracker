using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Seeding;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the vehicle makes seed (ADR-0042, ADR-0043), which replaced the embedded data file of the upstream project and the
///              list in the domain: it holds the 39 curated makes in the order the screens show them, no code is ever renamed or removed
///              (the accounts store the codes), "other" is not in it because the phone adds it, no alias leads to two makes, and the
///              spellings of the proposal and of the Open EV Data brands resolve to the right code.
/// </summary>
public sealed class ReferenceSeedReaderVehicleMakesTests
{
	#region Static Instances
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
	/// Verifies that the seed keeps every released code with its display name, in the order of the screens, without "other".
	/// </summary>
	[Fact]
	public void ReadVehicleMakes_Seed_ShouldKeepEveryReleasedCodeInOrderWithoutOther()
	{
		var makes = ReferenceSeedReader.ReadVehicleMakes();

		makes.Select(make => make.Code).Should().Equal(ReleasedCodes);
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
	public void ReadVehicleMakes_Spelling_ShouldResolveToTheCode(string spelling, string expected)
	{
		var resolver = VehicleMakeResolver.Create(ReferenceSeedReader.ReadVehicleMakes());

		resolver.IsSuccess.Should().BeTrue(resolver.IsFailure ? resolver.Error.Message : string.Empty);
		resolver.Value.Resolve(spelling).Should().Be(expected);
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
