using System.Text;
using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.CoverageAreas.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the shapes of the parking data value objects: <see cref="AreaCode"/>, <see cref="FailureCode"/>,
///              <see cref="ContentHash"/> and <see cref="RefreshSchedule"/>.
/// </summary>
public sealed class ParkingDataValueObjectsTests
{
	#region Area Code Tests
	/// <summary>
	/// Verifies that municipality slugs and the region code are accepted.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData("bruxelles")]
	[InlineData("sint-jans-molenbeek")]
	[InlineData("region")]
	[InlineData("a1")]
	public void AreaCode_Create_Slug_ShouldSucceed(string text)
	{
		AreaCode.Create(text).Value.Value.Should().Be(text);
	}

	/// <summary>
	/// Verifies that blank, upper-case, digit-first, double-hyphen, trailing-hyphen and over-long codes are refused.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("Bruxelles")]
	[InlineData("1000")]
	[InlineData("sint--gillis")]
	[InlineData("ixelles-")]
	[InlineData("etterbeek_x")]
	[InlineData("abcdefghijabcdefghijabcdefghijabcdefghijk")]
	public void AreaCode_Create_NotASlug_ShouldFail(string? text)
	{
		AreaCode.Create(text).Error.Should().Be(CoverageAreaErrors.AreaCodeInvalid);
	}

	/// <summary>
	/// Verifies that only the region code says it is the region.
	/// </summary>
	[Fact]
	public void AreaCode_IsRegion_ShouldOnlyHoldForRegion()
	{
		AreaCode.Region.IsRegion.Should().BeTrue();
		AreaCode.Create("bruxelles").Value.IsRegion.Should().BeFalse();
	}
	#endregion

	#region Failure Code Tests
	/// <summary>
	/// Verifies that the dotted codes the clients use are accepted.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData("ParkingBrussels.Timeout")]
	[InlineData("Refresh.GuardRejected")]
	[InlineData("UrbIS.Http503.Retry")]
	public void FailureCode_Create_Dotted_ShouldSucceed(string text)
	{
		FailureCode.Create(text).Value.Value.Should().Be(text);
	}

	/// <summary>
	/// Verifies that undotted, lower-case, empty-segment and spaced codes are refused.
	/// </summary>
	/// <param name="text">The code.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("Timeout")]
	[InlineData("refresh.Guard")]
	[InlineData("Refresh..Guard")]
	[InlineData("Refresh.Guard Rejected")]
	public void FailureCode_Create_NotDotted_ShouldFail(string? text)
	{
		FailureCode.Create(text).Error.Should().Be(CoverageAreaErrors.FailureCodeInvalid);
	}
	#endregion

	#region Content Hash Tests
	/// <summary>
	/// Verifies that the hash of the bytes is their SHA-256 in lowercase hexadecimal, and that the stored text reads back equal.
	/// </summary>
	[Fact]
	public void ContentHash_Compute_ShouldBeLowercaseSha256()
	{
		var hash = ContentHash.Compute(Encoding.UTF8.GetBytes("abc"));

		hash.Value.Should().Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
		ContentHash.Create(hash.Value).Value.Should().Be(hash);
	}

	/// <summary>
	/// Verifies that a hash that is not 64 lowercase hexadecimal characters is refused.
	/// </summary>
	/// <param name="text">The hash.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("abc")]
	[InlineData("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD")]
	public void ContentHash_Create_BadShape_ShouldFail(string? text)
	{
		ContentHash.Create(text).Error.Should().Be(CoverageAreaErrors.ContentHashInvalid);
	}
	#endregion

	#region Refresh Schedule Tests
	/// <summary>
	/// Verifies that five- and six-field expressions are accepted, with their fields joined by single spaces.
	/// </summary>
	/// <param name="text">The expression.</param>
	/// <param name="expected">The normalised expression.</param>
	[Theory]
	[InlineData("30 2 * * *", "30 2 * * *")]
	[InlineData("  0   */6 * * MON-FRI ", "0 */6 * * MON-FRI")]
	[InlineData("0 30 2 * * ?", "0 30 2 * * ?")]
	public void RefreshSchedule_Create_Cron_ShouldNormalise(string text, string expected)
	{
		var schedule = RefreshSchedule.Create(text, enabled: true).Value;

		schedule.CronExpression.Should().Be(expected);
		schedule.Enabled.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that blank expressions, a wrong number of fields and foreign characters are refused.
	/// </summary>
	/// <param name="text">The expression.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("* * * *")]
	[InlineData("* * * * * * *")]
	[InlineData("30 2 * * ; rm")]
	public void RefreshSchedule_Create_NotCron_ShouldFail(string? text)
	{
		RefreshSchedule.Create(text, enabled: true).Error.Should().Be(CoverageAreaErrors.ScheduleCronInvalid);
	}
	#endregion
}
