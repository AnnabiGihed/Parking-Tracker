using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads and writes the counters of spot availability and the daily totals (ADR-0045 section 5). A counter is raised by one
///              <c>INSERT ... ON CONFLICT DO UPDATE</c> that adds to the stored number, so two events in the same bucket never overwrite
///              each other and no read comes before the write. Nothing here knows an account.
/// </summary>
internal sealed class AvailabilityCountStore : IAvailabilityCountStore
{
	#region Fields
	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityCountStore"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public AvailabilityCountStore(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IAvailabilityCountStore Implementation
	/// <inheritdoc />
	public async Task RaiseAsync(string segmentKey, ContributionKind kind, DateTimeOffset bucketStart, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrEmpty(segmentKey);
		var bucket = bucketStart.ToUniversalTime();
		var parked = kind == ContributionKind.Parked ? 1 : 0;
		var left = kind == ContributionKind.Left ? 1 : 0;
		_ = await dbContext.Database.ExecuteSqlAsync( // not-user-text: SQL
			$"""
			INSERT INTO availability_counts (segment_key, bucket_start, parked, "left")
			VALUES ({segmentKey}, {bucket}, {parked}, {left})
			ON CONFLICT (segment_key, bucket_start) DO UPDATE
			SET parked = availability_counts.parked + EXCLUDED.parked, "left" = availability_counts."left" + EXCLUDED."left"
			""",
			cancellationToken).ConfigureAwait(false); // not-user-text: SQL
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<BucketCount>> ReadBucketsAsync(DateTimeOffset firstBucket, DateTimeOffset endExclusive, CancellationToken cancellationToken)
	{
		var first = firstBucket.ToUniversalTime();
		var last = endExclusive.ToUniversalTime();
		var rows = await dbContext.Set<AvailabilityCountRow>().AsNoTracking()
			.Where(row => row.BucketStart >= first && row.BucketStart < last)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return [.. rows.Select(row => new BucketCount(row.SegmentKey, row.BucketStart, row.Parked, row.Left))];
	}

	/// <inheritdoc />
	public async Task AddDailyTotalsAsync(DateOnly day, int eventsReceived, int eventsCounted, int segmentsPublished, CancellationToken cancellationToken)
	{
		_ = await dbContext.Database.ExecuteSqlAsync( // not-user-text: SQL
			$"""
			INSERT INTO availability_daily_totals (day, events_received, events_counted, segments_published)
			VALUES ({day}, {eventsReceived}, {eventsCounted}, {segmentsPublished})
			ON CONFLICT (day) DO UPDATE
			SET events_received = availability_daily_totals.events_received + EXCLUDED.events_received,
				events_counted = availability_daily_totals.events_counted + EXCLUDED.events_counted,
				segments_published = availability_daily_totals.segments_published + EXCLUDED.segments_published
			""",
			cancellationToken).ConfigureAwait(false); // not-user-text: SQL
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<DailyTotal>> ReadDailyTotalsAsync(DateOnly since, CancellationToken cancellationToken)
	{
		var rows = await dbContext.Set<AvailabilityDailyTotalRow>().AsNoTracking()
			.Where(row => row.Day >= since)
			.OrderByDescending(row => row.Day)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return [.. rows.Select(row => new DailyTotal(row.Day, row.EventsReceived, row.EventsCounted, row.SegmentsPublished))];
	}

	/// <inheritdoc />
	public async Task<DeletedCounts> DeleteExpiredAsync(DateTimeOffset countsBefore, DateOnly totalsBefore, CancellationToken cancellationToken)
	{
		var cutoff = countsBefore.ToUniversalTime();
		var counters = await dbContext.Set<AvailabilityCountRow>().Where(row => row.BucketStart < cutoff).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
		var totals = await dbContext.Set<AvailabilityDailyTotalRow>().Where(row => row.Day < totalsBefore).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
		return new DeletedCounts(counters, totals);
	}
	#endregion
}
