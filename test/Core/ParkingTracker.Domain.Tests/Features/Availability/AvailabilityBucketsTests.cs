using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilityBuckets"/> (ADR-0045 section 3): buckets of 10 minutes aligned on Brussels time,
///              including around both clock changes of 2026, where no bucket may be missing, repeated or shifted.
/// </summary>
public sealed class AvailabilityBucketsTests
{
	#region StartOf Tests
	/// <summary>
	/// Verifies that an instant lies in the bucket that starts at the last multiple of 10 minutes, in any offset.
	/// </summary>
	/// <param name="instant">The instant.</param>
	/// <param name="expected">The start of its bucket, in UTC.</param>
	[Theory]
	[InlineData("2026-12-18T14:37:59+00:00", "2026-12-18T14:30:00+00:00")]
	[InlineData("2026-12-18T15:30:00+01:00", "2026-12-18T14:30:00+00:00")]
	[InlineData("2026-12-18T14:40:00+00:00", "2026-12-18T14:40:00+00:00")]
	[InlineData("2026-12-18T14:39:59.9999999+00:00", "2026-12-18T14:30:00+00:00")]
	public void StartOf_Instant_ShouldBeTheLastMultipleOfTenMinutes(string instant, string expected)
	{
		AvailabilityBuckets.StartOf(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
	}

	/// <summary>
	/// Verifies that around the change to summer time (the clocks go from 02:00 to 03:00 on 2026-03-29, at 01:00 UTC) every bucket starts
	/// on a multiple of 10 minutes of the Brussels clock and follows the one before by 10 minutes, so the missing hour makes no gap in the series.
	/// </summary>
	[Fact]
	public void StartOf_AroundTheChangeToSummerTime_ShouldFollowTheBrusselsClockWithoutAGap()
	{
		AssertSeriesAround(new DateTimeOffset(2026, 3, 29, 0, 35, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 29, 1, 25, 0, TimeSpan.Zero));

		BrusselsClock(AvailabilityBuckets.StartOf(new DateTimeOffset(2026, 3, 29, 0, 59, 59, TimeSpan.Zero))).Should().Be("2026-03-29 01:50");
		BrusselsClock(AvailabilityBuckets.StartOf(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero))).Should().Be("2026-03-29 03:00");
	}

	/// <summary>
	/// Verifies that around the change to winter time (the clocks go from 03:00 back to 02:00 on 2026-10-25, at 01:00 UTC) the repeated hour
	/// gives two different series of buckets, each 10 minutes after the last, and none is counted twice.
	/// </summary>
	[Fact]
	public void StartOf_AroundTheChangeToWinterTime_ShouldGiveDistinctBucketsForTheRepeatedHour()
	{
		AssertSeriesAround(new DateTimeOffset(2026, 10, 24, 23, 35, 0, TimeSpan.Zero), new DateTimeOffset(2026, 10, 25, 1, 25, 0, TimeSpan.Zero));

		var firstTwoOclock = AvailabilityBuckets.StartOf(new DateTimeOffset(2026, 10, 25, 0, 5, 0, TimeSpan.Zero));
		var secondTwoOclock = AvailabilityBuckets.StartOf(new DateTimeOffset(2026, 10, 25, 1, 5, 0, TimeSpan.Zero));
		BrusselsClock(firstTwoOclock).Should().Be("2026-10-25 02:00");
		BrusselsClock(secondTwoOclock).Should().Be("2026-10-25 02:00");
		secondTwoOclock.Should().Be(firstTwoOclock.AddHours(1));
	}
	#endregion

	#region NextBoundaryAfter Tests
	/// <summary>
	/// Verifies that the next boundary is the start of the next bucket, and that an instant on a boundary gives the one after it.
	/// </summary>
	[Fact]
	public void NextBoundaryAfter_Instant_ShouldBeTheStartOfTheNextBucket()
	{
		AvailabilityBuckets.NextBoundaryAfter(new DateTimeOffset(2026, 12, 18, 14, 37, 0, TimeSpan.Zero)).Should().Be(new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero));
		AvailabilityBuckets.NextBoundaryAfter(new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero)).Should().Be(new DateTimeOffset(2026, 12, 18, 14, 50, 0, TimeSpan.Zero));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Walks the buckets minute by minute between two instants and checks that each start is a multiple of 10 minutes of the Brussels clock
	/// and that a bucket changes exactly 10 minutes after the one before it.
	/// </summary>
	/// <param name="from">The first instant.</param>
	/// <param name="until">The last instant.</param>
	private static void AssertSeriesAround(DateTimeOffset from, DateTimeOffset until)
	{
		var previous = AvailabilityBuckets.StartOf(from);
		for (var instant = from; instant <= until; instant = instant.AddMinutes(1))
		{
			var start = AvailabilityBuckets.StartOf(instant);
			(BrusselsTime.At(start).MinuteOfDay % AvailabilityThresholds.BucketMinutes).Should().Be(0, $"{start:O} starts on a Brussels multiple of 10 minutes");
			if (start != previous)
			{
				(start - previous).Should().Be(AvailabilityThresholds.Bucket);
				previous = start;
			}
		}
	}

	/// <summary>
	/// Writes an instant on the Brussels clock.
	/// </summary>
	/// <param name="instant">The instant.</param>
	/// <returns>The date and the hour and minute in Brussels.</returns>
	private static string BrusselsClock(DateTimeOffset instant)
	{
		return TimeZoneInfo.ConvertTime(instant, BrusselsTime.Zone).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
	}
	#endregion
}
