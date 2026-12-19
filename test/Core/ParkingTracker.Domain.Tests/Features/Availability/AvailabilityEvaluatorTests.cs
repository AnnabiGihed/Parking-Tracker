using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilityEvaluator"/> (ADR-0045 section 3): the thresholds k = 3 and 2, departures against
///              arrivals including a tie, the newest departure being in the last two buckets, the window of three closed buckets, the
///              activation at 50 opted-in accounts (49 and 50), and segments that are not enabled.
/// </summary>
public sealed class AvailabilityEvaluatorTests
{
	#region Static Instances
	/// <summary>
	/// The boundary the evaluation runs at: the start of the open bucket.
	/// </summary>
	private static readonly DateTimeOffset Boundary = new(2026, 12, 18, 14, 30, 0, TimeSpan.Zero);

	/// <summary>
	/// The one segment of the tests, enabled.
	/// </summary>
	private static readonly IReadOnlySet<string> Enabled = new HashSet<string>(StringComparer.Ordinal) { "seg" };
	#endregion

	#region Threshold Tests
	/// <summary>
	/// Verifies that three departures and no arrival in the last buckets make the segment available.
	/// </summary>
	[Fact]
	public void Evaluate_ThreeDeparturesAndNoArrival_ShouldBeAvailable()
	{
		var counts = new[] { Bucket(-10, parked: 0, left: 3) };

		AvailabilityEvaluator.Evaluate(counts, Enabled, Boundary, AvailabilityThresholds.MinimumOptedInAccounts).Should().BeEquivalentTo("seg");
	}

	/// <summary>
	/// Verifies that two departures, one under k, are not enough, and that the same two make it with a third.
	/// </summary>
	[Fact]
	public void Evaluate_TwoDepartures_ShouldNotBeAvailableButThreeShouldBe()
	{
		var two = new[] { Bucket(-10, 0, 1), Bucket(-20, 0, 1) };
		var three = new[] { Bucket(-10, 0, 1), Bucket(-20, 0, 1), Bucket(-30, 0, 1) };

		AvailabilityEvaluator.Evaluate(two, Enabled, Boundary, 50).Should().BeEmpty();
		AvailabilityEvaluator.Evaluate(three, Enabled, Boundary, 50).Should().BeEquivalentTo("seg");
	}

	/// <summary>
	/// Verifies that as many arrivals as departures is not available, and that one more departure is.
	/// </summary>
	[Fact]
	public void Evaluate_DeparturesEqualToArrivals_ShouldNotBeAvailable()
	{
		var tie = new[] { Bucket(-10, parked: 3, left: 3) };
		var ahead = new[] { Bucket(-10, parked: 3, left: 4) };

		AvailabilityEvaluator.Evaluate(tie, Enabled, Boundary, 50).Should().BeEmpty();
		AvailabilityEvaluator.Evaluate(ahead, Enabled, Boundary, 50).Should().BeEquivalentTo("seg");
	}

	/// <summary>
	/// Verifies that departures that all lie in the oldest bucket of the window leave the segment not available, because the newest
	/// departure must be in the last two buckets.
	/// </summary>
	[Fact]
	public void Evaluate_NewestDepartureInTheOldestBucket_ShouldNotBeAvailable()
	{
		var old = new[] { Bucket(-30, 0, 5) };
		var newest = new[] { Bucket(-30, 0, 5), Bucket(-20, 0, 0), Bucket(-10, 0, 1) };

		AvailabilityEvaluator.Evaluate(old, Enabled, Boundary, 50).Should().BeEmpty();
		AvailabilityEvaluator.Evaluate(newest, Enabled, Boundary, 50).Should().BeEquivalentTo("seg");
	}
	#endregion

	#region Window Tests
	/// <summary>
	/// Verifies that buckets older than three closed buckets and the open bucket itself are not read.
	/// </summary>
	[Fact]
	public void Evaluate_BucketsOutsideTheWindow_ShouldBeIgnored()
	{
		var counts = new[] { Bucket(-40, 0, 9), Bucket(0, 0, 9), Bucket(10, 0, 9) };

		AvailabilityEvaluator.Evaluate(counts, Enabled, Boundary, 50).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a segment that is not in the enabled set is never listed, whatever its counts.
	/// </summary>
	[Fact]
	public void Evaluate_SegmentNotEnabled_ShouldNotBeListed()
	{
		var counts = new[] { Bucket(-10, 0, 9) with { SegmentKey = "other" } };

		AvailabilityEvaluator.Evaluate(counts, Enabled, Boundary, 50).Should().BeEmpty();
	}
	#endregion

	#region Activation Tests
	/// <summary>
	/// Verifies that 49 opted-in accounts publish nothing and 50 do.
	/// </summary>
	/// <param name="accounts">The opted-in accounts that were seen.</param>
	/// <param name="published">Whether the segment is published.</param>
	[Theory]
	[InlineData(49, false)]
	[InlineData(50, true)]
	[InlineData(0, false)]
	public void Evaluate_OptedInAccounts_ShouldActivateTheRegionAtFifty(int accounts, bool published)
	{
		var counts = new[] { Bucket(-10, 0, 3) };

		AvailabilityEvaluator.Evaluate(counts, Enabled, Boundary, accounts).Count.Should().Be(published ? 1 : 0);
	}

	/// <summary>
	/// Verifies that missing arguments are refused.
	/// </summary>
	[Fact]
	public void Evaluate_MissingArguments_ShouldThrow()
	{
		((Func<object>)(() => AvailabilityEvaluator.Evaluate(null!, Enabled, Boundary, 50))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => AvailabilityEvaluator.Evaluate([], null!, Boundary, 50))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the counters of the segment in the bucket that starts the given minutes after the boundary.
	/// </summary>
	/// <param name="minutes">The start of the bucket, in minutes from the boundary; negative for a closed bucket.</param>
	/// <param name="parked">The arrivals.</param>
	/// <param name="left">The departures.</param>
	/// <returns>The counters.</returns>
	private static BucketCount Bucket(int minutes, int parked, int left)
	{
		return new BucketCount("seg", Boundary.AddMinutes(minutes), parked, left);
	}
	#endregion
}
