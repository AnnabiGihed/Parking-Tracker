using ParkingTracker.Domain.Features.OccupiedSpaces.Services;

namespace ParkingTracker.Domain.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="OccupiedSpaceRules"/> (ADR-0054): the end of a claim falls on a whole hour and never before the 72
///              hours are over, so it does not tell the minute a driver parked, and only a published notice version is accepted.
/// </summary>
public sealed class OccupiedSpaceRulesTests
{
	#region Tests
	/// <summary>
	/// Verifies that a claim ends on the first whole hour that is at least 72 hours away, in UTC.
	/// </summary>
	/// <param name="now">The moment of the claim.</param>
	/// <param name="expected">The end.</param>
	[Theory]
	[InlineData("2026-12-23T10:17:42+00:00", "2026-12-26T11:00:00+00:00")]
	[InlineData("2026-12-23T10:00:00+00:00", "2026-12-26T10:00:00+00:00")]
	[InlineData("2026-12-23T10:17:42+01:00", "2026-12-26T10:00:00+00:00")]
	public void ExpiryFrom_AnyMoment_ShouldEndOnAWholeHourAfter72Hours(string now, string expected)
	{
		var end = OccupiedSpaceRules.ExpiryFrom(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));

		end.Should().Be(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
		end.Offset.Should().Be(TimeSpan.Zero);
	}

	/// <summary>
	/// Verifies that the current notice is accepted and any other text is not.
	/// </summary>
	[Fact]
	public void AcceptsNotice_ShouldAcceptOnlyAPublishedVersion()
	{
		OccupiedSpaceRules.AcceptsNotice(OccupiedSpaceRules.NoticeVersion).Should().BeTrue();
		OccupiedSpaceRules.AcceptsNotice("v1").Should().BeFalse();
		OccupiedSpaceRules.AcceptsNotice(null).Should().BeFalse();
	}
	#endregion
}
