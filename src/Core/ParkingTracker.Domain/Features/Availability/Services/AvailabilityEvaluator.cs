using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides which street segments are available at a bucket boundary (ADR-0045 section 3), as a pure function of the counts:
///              the rules and their numbers are in <see cref="AvailabilityThresholds"/>. It reads the last closed buckets before the
///              boundary, publishes nothing at all while too few opted-in accounts were seen, and never lists a segment that is
///              not enabled. The answer is a state only; no count leaves this type.
/// </summary>
public static class AvailabilityEvaluator
{
	#region Public Methods
	/// <summary>
	/// Evaluates the segments at a boundary.
	/// </summary>
	/// <param name="counts">The counters read for the window; rows outside the last closed buckets are ignored.</param>
	/// <param name="enabledKeys">The keys of the segments that are enabled and not retired.</param>
	/// <param name="boundary">The start of the current bucket, which is the end of the window.</param>
	/// <param name="optedInAccounts">The opted-in accounts seen in the activity window.</param>
	/// <returns>The keys of the available segments, empty when the region is not activated.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="counts"/> or <paramref name="enabledKeys"/> is <see langword="null"/>.</exception>
	public static IReadOnlySet<string> Evaluate(IEnumerable<BucketCount> counts, IReadOnlySet<string> enabledKeys, DateTimeOffset boundary, int optedInAccounts)
	{
		ArgumentNullException.ThrowIfNull(counts);
		ArgumentNullException.ThrowIfNull(enabledKeys);
		if (optedInAccounts < AvailabilityThresholds.MinimumOptedInAccounts)
		{
			return new HashSet<string>(StringComparer.Ordinal);
		}

		var windowStart = boundary - (AvailabilityThresholds.Bucket * AvailabilityThresholds.WindowBuckets);
		var freshStart = boundary - (AvailabilityThresholds.Bucket * AvailabilityThresholds.FreshBuckets);
		return counts
			.Where(count => count.BucketStart >= windowStart && count.BucketStart < boundary && enabledKeys.Contains(count.SegmentKey))
			.GroupBy(count => count.SegmentKey, StringComparer.Ordinal)
			.Where(segment => IsAvailable(segment, freshStart))
			.Select(segment => segment.Key)
			.ToHashSet(StringComparer.Ordinal);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Applies the rules to the buckets of one segment.
	/// </summary>
	/// <param name="buckets">The buckets of the segment inside the window.</param>
	/// <param name="freshStart">The start of the oldest bucket in which the newest departure may lie.</param>
	/// <returns><see langword="true"/> when the segment has enough departures, more than arrivals, and a departure that is recent.</returns>
	private static bool IsAvailable(IEnumerable<BucketCount> buckets, DateTimeOffset freshStart)
	{
		var rows = buckets.ToList();
		var left = rows.Sum(row => row.Left);
		var parked = rows.Sum(row => row.Parked);
		var newestLeftIsFresh = rows.Exists(row => row.Left > 0 && row.BucketStart >= freshStart);
		return left >= AvailabilityThresholds.MinimumLeft && left > parked && newestLeftIsFresh;
	}
	#endregion
}
