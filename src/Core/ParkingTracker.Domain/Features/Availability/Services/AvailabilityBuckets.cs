namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Cuts time into the 10-minute buckets of ADR-0045 section 3. Brussels is a whole number of hours from UTC, in winter and in
///              summer and on both days of a clock change, so a bucket aligned on Brussels time starts at the same instant as one aligned
///              on UTC: the arithmetic is done on UTC ticks and no local time, and no repeated or missing hour, can shift a boundary.
/// </summary>
public static class AvailabilityBuckets
{
	#region Public Methods
	/// <summary>
	/// Gives the start of the bucket an instant lies in.
	/// </summary>
	/// <param name="instant">The instant, in any offset.</param>
	/// <returns>The start of the bucket, in UTC.</returns>
	public static DateTimeOffset StartOf(DateTimeOffset instant)
	{
		var ticks = instant.UtcTicks;
		var length = AvailabilityThresholds.Bucket.Ticks;
		return new DateTimeOffset(ticks - (ticks % length), TimeSpan.Zero);
	}

	/// <summary>
	/// Gives the first boundary after an instant, which is the start of the next bucket.
	/// </summary>
	/// <param name="instant">The instant, in any offset.</param>
	/// <returns>The next boundary, in UTC; an instant on a boundary gives the boundary after it.</returns>
	public static DateTimeOffset NextBoundaryAfter(DateTimeOffset instant)
	{
		return StartOf(instant) + AvailabilityThresholds.Bucket;
	}
	#endregion
}
