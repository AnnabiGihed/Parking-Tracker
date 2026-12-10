using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Domain.Tests.Features.CoverageAreas.ValueObjects.Publication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PublicationGuard"/>: an empty dataset is refused, a drop up to the maximum is accepted and a
///              drop beyond it refused, growth and a first publication pass, and the maximum is configurable per source.
/// </summary>
public sealed class PublicationGuardTests
{
	#region Default Guard Tests
	/// <summary>
	/// Verifies that a dataset without rows is refused, even as a first publication.
	/// </summary>
	/// <param name="published">The published row count.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(100)]
	public void Check_NoRows_ShouldReject(int? published)
	{
		var result = PublicationGuard.Default.Check(published, 0);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(CoverageAreaErrors.GuardNoRows);
		result.Error.Code.Should().Be(FailureCode.GuardRejectedValue);
	}

	/// <summary>
	/// Verifies that a drop of exactly 20 % is accepted.
	/// </summary>
	[Fact]
	public void Check_DropOfExactlyTwentyPercent_ShouldAccept()
	{
		PublicationGuard.Default.Check(1000, 800).IsSuccess.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a drop of one row beyond 20 % is refused with the guard code.
	/// </summary>
	[Fact]
	public void Check_DropBeyondTwentyPercent_ShouldReject()
	{
		var result = PublicationGuard.Default.Check(1000, 799);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(CoverageAreaErrors.GuardDropTooLarge(1000, 799, 20));
		result.Error.Code.Should().Be(FailureCode.GuardRejectedValue);
	}

	/// <summary>
	/// Verifies that a first publication, an equal count and growth are accepted.
	/// </summary>
	/// <param name="published">The published row count.</param>
	/// <param name="candidate">The candidate row count.</param>
	[Theory]
	[InlineData(null, 1)]
	[InlineData(500, 500)]
	[InlineData(500, 5000)]
	public void Check_FirstEqualOrGrowing_ShouldAccept(int? published, int candidate)
	{
		PublicationGuard.Default.Check(published, candidate).IsSuccess.Should().BeTrue();
	}
	#endregion

	#region Configured Guard Tests
	/// <summary>
	/// Verifies that a source configured for 50 % accepts a half and refuses less.
	/// </summary>
	[Fact]
	public void Check_ConfiguredFiftyPercent_ShouldMoveTheLimit()
	{
		var guard = PublicationGuard.Create(50).Value;

		guard.Check(200, 100).IsSuccess.Should().BeTrue();
		guard.Check(200, 99).IsFailure.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a source configured for 0 % refuses any drop.
	/// </summary>
	[Fact]
	public void Check_ConfiguredZeroPercent_ShouldRefuseAnyDrop()
	{
		var guard = PublicationGuard.Create(0).Value;

		guard.Check(200, 200).IsSuccess.Should().BeTrue();
		guard.Check(200, 199).IsFailure.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a maximum drop outside 0 to 100 percent is refused.
	/// </summary>
	/// <param name="percent">The maximum drop.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(101)]
	public void Create_OutOfRange_ShouldFail(int percent)
	{
		PublicationGuard.Create(percent).Error.Should().Be(CoverageAreaErrors.GuardDropInvalid);
	}
	#endregion
}
