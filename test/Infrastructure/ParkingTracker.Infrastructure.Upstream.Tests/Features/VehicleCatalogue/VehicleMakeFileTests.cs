using ParkingTracker.Domain.Features.VehicleCatalogue.Errors;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Makes;
using ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the embedded make file <c>vehicle-makes.json</c> and its reader: every code of the device make list is in it
///              (ADR-0031: a code is never renamed or removed), no alias leads to two codes, the aliases of the proposal resolve,
///              and a damaged file is a failure.
/// </summary>
public sealed class VehicleMakeFileTests
{
	#region Embedded File Tests
	/// <summary>
	/// Verifies that every make code of the device list, except "other", is in the file with the same display name.
	/// </summary>
	[Fact]
	public void LoadEmbedded_DeviceMakes_ShouldAllBePresentWithTheirNames()
	{
		var entries = VehicleMakeFile.LoadEmbedded().Value.Entries;

		foreach (var make in VehicleMakes.All.Where(make => !string.Equals(make.Code, VehicleMakes.Other, StringComparison.Ordinal)))
		{
			entries.Should().Contain(entry => string.Equals(entry.Code, make.Code, StringComparison.Ordinal) && string.Equals(entry.Name, make.Name, StringComparison.Ordinal), $"the code {make.Code} is never renamed or removed");
		}

		entries.Select(entry => entry.Code).Should().OnlyHaveUniqueItems();
	}

	/// <summary>
	/// Verifies that the file loads, which also proves that no alias leads to two make codes.
	/// </summary>
	[Fact]
	public void LoadEmbedded_File_ShouldHaveNoAliasOfTwoMakes()
	{
		var result = VehicleMakeFile.LoadEmbedded();

		result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : string.Empty);
	}

	/// <summary>
	/// Verifies the spellings of the proposal and of the Open EV Data brands.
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
	public void LoadEmbedded_Spelling_ShouldResolveToTheCode(string spelling, string expected)
	{
		VehicleMakeFile.LoadEmbedded().Value.Resolve(spelling).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a make that the file does not list resolves to none.
	/// </summary>
	[Fact]
	public void LoadEmbedded_UnlistedMake_ShouldResolveToNone()
	{
		VehicleMakeFile.LoadEmbedded().Value.Resolve("Lightyear").Should().BeNull();
	}
	#endregion

	#region Parse Tests
	/// <summary>
	/// Verifies that an alias for two makes in a file is refused.
	/// </summary>
	[Fact]
	public void Parse_AliasOfTwoMakes_ShouldFail()
	{
		const string json = "{\"makes\":[{\"code\":\"a\",\"name\":\"A\",\"aliases\":[\"X\"]},{\"code\":\"b\",\"name\":\"B\",\"aliases\":[\"x\"]}]}";

		VehicleMakeFile.Parse(json).Error.Should().Be(VehicleCatalogueErrors.MakeAliasAmbiguous("X", "a", "b"));
	}

	/// <summary>
	/// Verifies that damaged files are failures and not exceptions.
	/// </summary>
	/// <param name="json">The file content.</param>
	[Theory]
	[InlineData("not json")]
	[InlineData("{}")]
	[InlineData("{\"makes\":[{\"code\":\"a\"}]}")]
	[InlineData("{\"makes\":[{\"name\":\"A\"}]}")]
	public void Parse_DamagedFile_ShouldFail(string json)
	{
		VehicleMakeFile.Parse(json).Error.Code.Should().Be("VehicleMakeFile.Invalid");
	}
	#endregion
}
