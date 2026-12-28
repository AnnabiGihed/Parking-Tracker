using System.Text.Json;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Seeding;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests the one door to the seed files (ADR-0043): a file that is embedded opens and holds valid JSON, among them the
///              points of the shadow comparison that became seed data in step 12, and a file that is not embedded or has no name fails
///              the same way for every seed.
/// </summary>
public sealed class SeedFileTests
{
	#region Open Tests
	/// <summary>
	/// Verifies that the shadow points seed opens and holds a list of points.
	/// </summary>
	[Fact]
	public void OpenRead_ShadowPoints_ShouldHoldTheListOfPoints()
	{
		using var stream = SeedFile.OpenRead(SeedFile.ShadowPoints);
		using var document = JsonDocument.Parse(stream);

		document.RootElement.GetProperty("points").GetArrayLength().Should().BeGreaterThanOrEqualTo(30);
	}

	/// <summary>
	/// Verifies that every seed file of the folder is embedded.
	/// </summary>
	/// <param name="fileName">The file name.</param>
	[Theory]
	[InlineData("municipalities.json")]
	[InlineData("city-sectors.json")]
	[InlineData("tolerance-sectors.json")]
	[InlineData("vehicle-makes.json")]
	[InlineData("lez-rules.json")]
	[InlineData("shadow-points.json")]
	public void OpenRead_AnEmbeddedSeed_ShouldOpen(string fileName)
	{
		using var stream = SeedFile.OpenRead(fileName);

		stream.Length.Should().BeGreaterThan(0);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a file that is not embedded is a defect of the build.
	/// </summary>
	[Fact]
	public void OpenRead_AFileThatIsNotEmbedded_ShouldThrowInvalidData()
	{
		var open = () => SeedFile.OpenRead("missing.json");

		open.Should().Throw<InvalidDataException>().WithMessage("*missing.json*");
	}

	/// <summary>
	/// Verifies that an empty name is refused.
	/// </summary>
	[Fact]
	public void OpenRead_WithoutAName_ShouldThrow()
	{
		var open = () => SeedFile.OpenRead(string.Empty);

		open.Should().Throw<ArgumentException>();
	}
	#endregion
}
