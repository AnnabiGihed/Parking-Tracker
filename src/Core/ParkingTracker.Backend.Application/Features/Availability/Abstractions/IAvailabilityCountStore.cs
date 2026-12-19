using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the counters of spot availability and to the daily totals of the admin app (ADR-0045 section 5). A counter
///              holds a segment key, a bucket start and two numbers: never an account, a device, a position or a receive time. Counters
///              are raised in the database in one statement, so concurrent events never lose a count.
/// </summary>
public interface IAvailabilityCountStore
{
	#region Methods
	/// <summary>
	/// Raises the counter of a kind for a segment in a bucket by one, creating the row when it is the first event.
	/// </summary>
	/// <param name="segmentKey">The key of the segment.</param>
	/// <param name="kind">Which counter to raise.</param>
	/// <param name="bucketStart">The start of the bucket, a multiple of 10 minutes in UTC.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the counter is raised.</returns>
	Task RaiseAsync(string segmentKey, ContributionKind kind, DateTimeOffset bucketStart, CancellationToken cancellationToken);

	/// <summary>
	/// Reads the counters of the buckets that start in a period.
	/// </summary>
	/// <param name="firstBucket">The first bucket start to read, inclusive.</param>
	/// <param name="endExclusive">The end of the period, exclusive.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the counters of every segment and bucket in the period.</returns>
	Task<IReadOnlyList<BucketCount>> ReadBucketsAsync(DateTimeOffset firstBucket, DateTimeOffset endExclusive, CancellationToken cancellationToken);

	/// <summary>
	/// Adds to the totals of a day, creating the row of the day when it is the first.
	/// </summary>
	/// <param name="day">The Brussels day.</param>
	/// <param name="eventsReceived">The events received to add.</param>
	/// <param name="eventsCounted">The events counted to add.</param>
	/// <param name="segmentsPublished">The published segments to add.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the totals are added.</returns>
	Task AddDailyTotalsAsync(DateOnly day, int eventsReceived, int eventsCounted, int segmentsPublished, CancellationToken cancellationToken);

	/// <summary>
	/// Reads the daily totals from a day on.
	/// </summary>
	/// <param name="since">The first day to read, inclusive.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the totals, newest day first.</returns>
	Task<IReadOnlyList<DailyTotal>> ReadDailyTotalsAsync(DateOnly since, CancellationToken cancellationToken);

	/// <summary>
	/// Deletes the counters of buckets that started before an instant and the daily totals of days before a day.
	/// </summary>
	/// <param name="countsBefore">Counter rows whose bucket started before this instant are deleted.</param>
	/// <param name="totalsBefore">Daily totals of days before this day are deleted.</param>
	/// <param name="cancellationToken">Cancels the delete.</param>
	/// <returns>A task with the number of counter rows and total rows deleted.</returns>
	Task<DeletedCounts> DeleteExpiredAsync(DateTimeOffset countsBefore, DateOnly totalsBefore, CancellationToken cancellationToken);
	#endregion
}
