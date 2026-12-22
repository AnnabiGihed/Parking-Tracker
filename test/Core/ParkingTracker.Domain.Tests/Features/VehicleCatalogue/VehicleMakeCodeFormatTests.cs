using ParkingTracker.Domain.Features.VehicleCatalogue.Services;

namespace ParkingTracker.Domain.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="VehicleMakeCodeFormat"/>: the codes of the curated makes are well formed, and an empty,
///              too long, upper-case, accented, spaced or badly hyphenated text is not.
/// </summary>
public sealed class VehicleMakeCodeFormatTests
{
	#region Valid Code Tests
	/// <summary>
	/// Verifies that the shapes of the curated codes are accepted.
	/// </summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData("tesla")]
	[InlineData("mercedes-benz")]
	[InlineData("lynk-co")]
	[InlineData("alfa-romeo")]
	[InlineData("ds")]
	[InlineData("bmw")]
	[InlineData("a3")]
	[InlineData("7")]
	public void IsValid_WithTheShapeOfACuratedCode_ShouldBeTrue(string code)
	{
		VehicleMakeCodeFormat.IsValid(code).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a code of exactly the largest length is accepted and one character more is not.
	/// </summary>
	[Fact]
	public void IsValid_AtTheLengthLimit_ShouldAcceptTheLimitAndRefuseOneMore()
	{
		VehicleMakeCodeFormat.IsValid(new string('a', VehicleMakeCodeFormat.MaximumLength)).Should().BeTrue();
		VehicleMakeCodeFormat.IsValid(new string('a', VehicleMakeCodeFormat.MaximumLength + 1)).Should().BeFalse();
	}
	#endregion

	#region Invalid Code Tests
	/// <summary>
	/// Verifies that a malformed text is refused.
	/// </summary>
	/// <param name="code">The text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("Tesla")]
	[InlineData("TESLA")]
	[InlineData("-tesla")]
	[InlineData("tesla-")]
	[InlineData("mercedes--benz")]
	[InlineData("-")]
	[InlineData("mercedes benz")]
	[InlineData("mercedes_benz")]
	[InlineData("citro\u00EBn")]
	[InlineData("tesla/models")]
	[InlineData("..")]
	[InlineData("a%20b")]
	[InlineData("tesla\n")]
	public void IsValid_WithAMalformedText_ShouldBeFalse(string? code)
	{
		VehicleMakeCodeFormat.IsValid(code).Should().BeFalse();
	}
	#endregion
}
