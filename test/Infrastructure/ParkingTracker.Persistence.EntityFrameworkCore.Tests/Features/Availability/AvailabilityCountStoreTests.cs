using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="AvailabilityCountStore"/> on a real PostGIS server (ADR-0045 section 3): the counter is raised atomically
///              even when many writers meet on one bucket, buckets are read by their range, the daily totals add up, and the clean-up cut-offs
///              delete exactly what is older than 24 hours and 30 days.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AvailabilityCountStoreTests
{
	#region Static Instances
	/// <summary>
	/// The start of the bucket of the tests.
	/// </summary>
	private static readonly DateTimeOffset Bucket = new(2026, 12, 18, 14, 30, 0, TimeSpan.Zero);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityCountStoreTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AvailabilityCountStoreTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Raise Tests
	/// <summary>
	/// Verifies that 40 writers that raise the same counter at once lose no increment, and that each kind has its own column.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Raise_ManyWritersOnOneBucket_ShouldLoseNoIncrement()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);

		await Task.WhenAll(Enumerable.Range(0, 40).Select(index => RaiseAsync(connection, "seg", index % 4 == 0 ? ContributionKind.Parked : ContributionKind.Left, Bucket)));

		var rows = await ReadAsync(connection, Bucket, Bucket.AddMinutes(10));
		rows.Should().ContainSingle().Which.Should().Be(new BucketCount("seg", Bucket, 10, 30));
	}

	/// <summary>
	/// Verifies that the range of a read includes its first bucket and excludes its end, and keeps the segments apart.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadBuckets_ShouldIncludeTheFirstBucketAndExcludeTheEnd()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await RaiseAsync(connection, "a", ContributionKind.Left, Bucket.AddMinutes(-10));
		await RaiseAsync(connection, "a", ContributionKind.Left, Bucket);
		await RaiseAsync(connection, "b", ContributionKind.Parked, Bucket.AddMinutes(10));

		var rows = await ReadAsync(connection, Bucket.AddMinutes(-10), Bucket.AddMinutes(10));

		rows.Select(row => (row.SegmentKey, row.BucketStart)).Should().BeEquivalentTo([("a", Bucket.AddMinutes(-10)), ("a", Bucket)]);
	}
	#endregion

	#region Totals Tests
	/// <summary>
	/// Verifies that the totals of a day add up across writes and that a read returns the days from the first one on, newest first.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DailyTotals_ShouldAddUpPerDay()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var day = new DateOnly(2026, 12, 18);
		await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => AddAsync(connection, day, 1, 1, 0)));
		await AddAsync(connection, day, 0, 0, 4);
		await AddAsync(connection, day.AddDays(-5), 2, 1, 0);

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var recent = await new AvailabilityCountStore(context).ReadDailyTotalsAsync(day.AddDays(-1), CancellationToken.None);
		var all = await new AvailabilityCountStore(context).ReadDailyTotalsAsync(day.AddDays(-30), CancellationToken.None);

		recent.Should().Equal(new DailyTotal(day, 10, 10, 4));
		all.Select(total => total.Day).Should().Equal(day, day.AddDays(-5));
	}
	#endregion

	#region Clean-up Tests
	/// <summary>
	/// Verifies that the clean-up deletes the counters that started before the cut-off and the totals of days before the cut-off, and keeps the rest.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DeleteExpired_ShouldDeleteOnlyWhatIsBeforeTheCutOffs()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var cutoff = Bucket;
		await RaiseAsync(connection, "old", ContributionKind.Left, cutoff.AddMinutes(-10));
		await RaiseAsync(connection, "edge", ContributionKind.Left, cutoff);
		await RaiseAsync(connection, "new", ContributionKind.Left, cutoff.AddMinutes(10));
		var day = new DateOnly(2026, 11, 19);
		await AddAsync(connection, day.AddDays(-1), 1, 1, 1);
		await AddAsync(connection, day, 1, 1, 1);

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var deleted = await new AvailabilityCountStore(context).DeleteExpiredAsync(cutoff, day, CancellationToken.None);

		deleted.Should().Be(new DeletedCounts(1, 1));
		(await ReadAsync(connection, cutoff.AddDays(-1), cutoff.AddDays(1))).Select(row => row.SegmentKey).Should().BeEquivalentTo("edge", "new");
		(await new AvailabilityCountStore(context).ReadDailyTotalsAsync(day.AddDays(-10), CancellationToken.None)).Select(total => total.Day).Should().Equal(day);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Raises a counter through a store of its own, as one request would.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="segment">The segment.</param>
	/// <param name="kind">The kind.</param>
	/// <param name="bucket">The start of the bucket.</param>
	/// <returns>A task that completes when the counter is raised.</returns>
	private static async Task RaiseAsync(string connection, string segment, ContributionKind kind, DateTimeOffset bucket)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new AvailabilityCountStore(context).RaiseAsync(segment, kind, bucket, CancellationToken.None).ConfigureAwait(false);
	}

	/// <summary>
	/// Adds to the totals of a day through a store of its own.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="day">The day.</param>
	/// <param name="received">The events received.</param>
	/// <param name="counted">The events counted.</param>
	/// <param name="published">The segments published.</param>
	/// <returns>A task that completes when the totals are written.</returns>
	private static async Task AddAsync(string connection, DateOnly day, int received, int counted, int published)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new AvailabilityCountStore(context).AddDailyTotalsAsync(day, received, counted, published, CancellationToken.None).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the buckets of a range.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="first">The first bucket.</param>
	/// <param name="end">The end of the range, excluded.</param>
	/// <returns>The counters.</returns>
	private static async Task<IReadOnlyList<BucketCount>> ReadAsync(string connection, DateTimeOffset first, DateTimeOffset end)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new AvailabilityCountStore(context).ReadBucketsAsync(first, end, CancellationToken.None).ConfigureAwait(false);
	}
	#endregion
}
