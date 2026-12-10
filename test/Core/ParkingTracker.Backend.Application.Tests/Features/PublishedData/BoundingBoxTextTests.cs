using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.PublishedData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="BoundingBoxText"/> (architecture 5.5): a box is four finite numbers in the order minLon, minLat,
///              maxLon, maxLat, inside the Brussels box with its edges, minimum below maximum, and no larger than the limits; each
///              limit is checked at its edge.
/// </summary>
public sealed class BoundingBoxTextTests
{
	#region Accepted Tests
	/// <summary>
	/// Verifies that a box is read in the order of the text, with the longitude first.
	/// </summary>
	[Fact]
	public void TryParse_ValidBox_ShouldReadItInTheOrderOfTheText()
	{
		var accepted = BoundingBoxText.TryParse("4.34,50.84,4.36,50.86", out var box, out var problem);

		accepted.Should().BeTrue();
		problem.Should().BeNull();
		box.West.Should().Be(4.34);
		box.South.Should().Be(50.84);
		box.East.Should().Be(4.36);
		box.North.Should().Be(50.86);
	}

	/// <summary>
	/// Verifies that spaces around the numbers are allowed and that the largest box and the whole-region edge are accepted.
	/// </summary>
	/// <param name="text">The box text.</param>
	[Theory]
	[InlineData(" 4.34 , 50.84 , 4.36 , 50.86 ")]
	[InlineData("4.23,50.75,4.31,50.80")]
	[InlineData("4.41,50.88,4.49,50.93")]
	public void TryParse_BoxOnTheLimits_ShouldBeAccepted(string text)
	{
		BoundingBoxText.TryParse(text, out _, out _).Should().BeTrue();
	}
	#endregion

	#region Refused Tests
	/// <summary>
	/// Verifies that a missing, malformed, reversed, outside or oversized box is refused with a reason that does not repeat it.
	/// </summary>
	/// <param name="text">The box text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("4.34,50.84,4.36")]
	[InlineData("4.34,50.84,4.36,50.86,1")]
	[InlineData("a,50.84,4.36,50.86")]
	[InlineData("NaN,50.84,4.36,50.86")]
	[InlineData("4.34,50.84,Infinity,50.86")]
	[InlineData("4.36,50.84,4.34,50.86")]
	[InlineData("4.34,50.86,4.36,50.84")]
	[InlineData("4.34,50.84,4.34,50.86")]
	[InlineData("4.22,50.84,4.24,50.86")]
	[InlineData("4.34,50.74,4.36,50.76")]
	[InlineData("4.47,50.84,4.50,50.86")]
	[InlineData("4.34,50.90,4.36,50.94")]
	[InlineData("4.30,50.80,4.3801,50.85")]
	[InlineData("4.30,50.80,4.35,50.8501")]
	public void TryParse_InvalidBox_ShouldBeRefusedWithAReason(string? text)
	{
		var accepted = BoundingBoxText.TryParse(text, out var box, out var problem);

		accepted.Should().BeFalse();
		box.Should().Be(default(ParkingTracker.Domain.Features.Shared.ValueObjects.Geo.GeoBox));
		problem.Should().NotBeNullOrWhiteSpace();
		if (!string.IsNullOrWhiteSpace(text))
		{
			problem.Should().NotContain(text.Trim(), "a refusal never repeats the box");
		}
	}

	/// <summary>
	/// Verifies that the result form carries a validation error for a refused box and the box for an accepted one.
	/// </summary>
	[Fact]
	public void Parse_RefusedAndAcceptedBoxes_ShouldGiveAValidationFailureAndTheBox()
	{
		var refused = BoundingBoxText.Parse("nope");
		var accepted = BoundingBoxText.Parse("4.34,50.84,4.36,50.86");

		refused.IsFailure.Should().BeTrue();
		refused.Error.Code.Should().Be(PublishedDataErrors.BoundingBoxInvalidCode);
		refused.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		accepted.IsSuccess.Should().BeTrue();
		accepted.Value.North.Should().Be(50.86);
	}
	#endregion

	#region Format Tests
	/// <summary>
	/// Verifies that the canonical text of a box reads back as the same box, whatever the culture of the machine.
	/// </summary>
	[Fact]
	public void Format_ShouldWriteTheTextThatParsesBackToTheSameBox()
	{
		_ = BoundingBoxText.TryParse("4.34,50.84,4.36,50.86", out var box, out _);

		var text = BoundingBoxText.Format(box);

		text.Should().Be("4.34,50.84,4.36,50.86");
		BoundingBoxText.Parse(text).Value.Should().Be(box);
	}
	#endregion
}
