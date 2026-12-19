using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="AvailabilitySegmentStore"/> and <see cref="ZoneSegmentResolver"/> on a real PostGIS server (ADR-0025):
///              the store reads the surfaces of the published zones snapshot, a rebuild adds the segments enabled, writing the same
///              result again changes nothing, a key no longer produced is retired with the day and a produced key comes back, a retired
///              segment is deleted after the cutoff, an area that was not rebuilt keeps its segments and the enabled flag survives; the
///              zones that the reader answers carry the key of their active segment and never one of a retired segment.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AvailabilitySegmentStoreTests
{
	#region Static Instances
	/// <summary>
	/// The day of the rebuilds of the tests.
	/// </summary>
	private static readonly DateOnly Today = new(2026, 12, 18);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilitySegmentStoreTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AvailabilitySegmentStoreTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that the store reads the surfaces of the published zones snapshot with the code of their area, and nothing when no snapshot is published.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadPublishedZoneSurfaces_AfterAPublication_ShouldReturnTheSurfacesOfTheArea()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		(await ReadSurfacesAsync(connection)).Should().BeEmpty();

		await PublishZonesAsync(connection);

		var areas = await ReadSurfacesAsync(connection);
		areas.Should().ContainSingle().Which.AreaCode.Should().Be("bruxelles");
		areas[0].Surfaces.Select(surface => surface.Id).Should().Equal("inside", "outside");
	}
	#endregion

	#region Apply Tests
	/// <summary>
	/// Verifies that a first rebuild adds the segments enabled and not retired, and that writing the same result again retires, deletes and changes nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Apply_FirstRebuildThenTheSame_ShouldAddEnabledSegmentsAndChangeNothingTheSecondTime()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);

		var first = await ApplyAsync(connection, produced, ["bruxelles"], Today);
		var second = await ApplyAsync(connection, produced, ["bruxelles"], Today);

		first.Should().Be(new SegmentRebuildCounts(2, 0, 0));
		second.Should().Be(new SegmentRebuildCounts(2, 0, 0));
		var rows = await ReadRowsAsync(connection);
		rows.Should().HaveCount(2).And.OnlyContain(row => row.Enabled && row.RetiredOn == null && string.Equals(row.AreaCode, "bruxelles", StringComparison.Ordinal));
		rows.Select(row => row.Key).Should().BeEquivalentTo(produced.Select(segment => segment.Key));
		rows.Select(row => row.FrenchStreet).Should().BeEquivalentTo("Zone inside", "Zone outside");
	}

	/// <summary>
	/// Verifies that a key that is no longer produced is retired with the day, that it comes back when it is produced again, and that
	/// the enabled flag of an existing row is never changed by a rebuild.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Apply_KeyNoLongerProduced_ShouldRetireItAndClearTheRetirementWhenItIsProducedAgain()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);
		_ = await ApplyAsync(connection, produced, ["bruxelles"], Today);
		await DisableAsync(connection, produced[1].Key);

		var retired = await ApplyAsync(connection, [produced[0]], ["bruxelles"], Today.AddDays(1));

		retired.Should().Be(new SegmentRebuildCounts(1, 1, 0));
		(await ReadRowsAsync(connection)).Single(row => string.Equals(row.Key, produced[1].Key, StringComparison.Ordinal)).RetiredOn.Should().Be(Today.AddDays(1));

		_ = await ApplyAsync(connection, produced, ["bruxelles"], Today.AddDays(2));

		var back = (await ReadRowsAsync(connection)).Single(row => string.Equals(row.Key, produced[1].Key, StringComparison.Ordinal));
		back.RetiredOn.Should().BeNull();
		back.Enabled.Should().BeFalse("a rebuild never switches a segment on again");
	}

	/// <summary>
	/// Verifies that a segment retired before the cutoff is deleted, one retired after it is kept, and the segments of an area that was
	/// not rebuilt are left alone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Apply_RetiredSegments_ShouldDeleteThePastTheCutoffAndKeepTheAreasThatWereNotRebuilt()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);
		var other = new AvailabilitySegment("0000000000000001", "uccle", "Rue Faider", "Rue Faider", produced[0].Shape);
		_ = await ApplyAsync(connection, [.. produced, other], ["bruxelles", "uccle"], Today);
		_ = await ApplyAsync(connection, [produced[0]], ["bruxelles"], Today);
		await using (var context = ParkingDataTestSupport.CreateContext(connection))
		{
			_ = await context.Database.ExecuteSqlAsync($"UPDATE availability_segments SET retired_on = {Today.AddDays(-31)} WHERE segment_key = {produced[1].Key}");
		}

		var counts = await ApplyAsync(connection, [produced[0]], ["bruxelles"], Today);

		counts.Should().Be(new SegmentRebuildCounts(1, 0, 1));
		(await ReadRowsAsync(connection)).Select(row => row.Key).Should().BeEquivalentTo(produced[0].Key, "0000000000000001");
	}

	/// <summary>
	/// Verifies that a stored segment comes back as a domain segment with its street names and shape, retired ones included.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadSegments_AfterARebuild_ShouldReturnEverySegmentWithItsShape()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);
		_ = await ApplyAsync(connection, produced, ["bruxelles"], Today);
		_ = await ApplyAsync(connection, [produced[0]], ["bruxelles"], Today);

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var stored = await new AvailabilitySegmentStore(context).ReadSegmentsAsync(null, CancellationToken.None);

		stored.Select(segment => segment.Key).Should().BeEquivalentTo(produced.Select(segment => segment.Key), "a retired segment is still read, so its key is never given away");
		stored.Single(segment => string.Equals(segment.Key, produced[0].Key, StringComparison.Ordinal)).Bounds.Should().Be(produced[0].Bounds);
	}
	#endregion

	#region Area And Concurrency Tests
	/// <summary>
	/// Verifies that reading one area gives only that area, and nothing for an area without a published zones snapshot.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_OneArea_ShouldGiveOnlyThatArea()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);
		_ = await ApplyAsync(connection, produced, ["bruxelles"], Today);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var store = new AvailabilitySegmentStore(context);

		(await store.ReadPublishedZoneSurfacesAsync("bruxelles", CancellationToken.None)).Should().ContainSingle().Which.AreaCode.Should().Be("bruxelles");
		(await store.ReadPublishedZoneSurfacesAsync("ixelles", CancellationToken.None)).Should().BeEmpty();
		(await store.ReadSegmentsAsync("bruxelles", CancellationToken.None)).Should().HaveCount(produced.Count);
		(await store.ReadSegmentsAsync("ixelles", CancellationToken.None)).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the store tells whether any segment is stored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AnySegment_BeforeAndAfterARebuild_ShouldTellWhetherTheTableIsEmpty()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		using (var before = ParkingDataTestSupport.CreateContext(connection))
		{
			(await new AvailabilitySegmentStore(before).AnySegmentAsync(CancellationToken.None)).Should().BeFalse();
		}

		_ = await ApplyAsync(connection, await BuildAsync(connection, []), ["bruxelles"], Today);

		using var after = ParkingDataTestSupport.CreateContext(connection);
		(await new AvailabilitySegmentStore(after).AnySegmentAsync(CancellationToken.None)).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that two rebuilds written at the same moment both succeed and leave one row per key.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Apply_TwoRebuildsAtTheSameTime_ShouldBothSucceedAndLeaveOneRowPerKey()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);

		var counts = await Task.WhenAll(ApplyAsync(connection, produced, ["bruxelles"], Today), ApplyAsync(connection, produced, ["bruxelles"], Today));

		counts.Should().OnlyContain(count => count.Produced == produced.Count);
		(await ReadRowsAsync(connection)).Select(row => row.Key).Should().BeEquivalentTo(produced.Select(segment => segment.Key));
	}
	#endregion

	#region Publishable Tests
	/// <summary>
	/// Verifies that a segment exists once it is stored, retired or not, and that only segments that are enabled and not retired are publishable.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ExistsAndReadPublishable_ShouldKnowEverySegmentButPublishOnlyEnabledActiveOnes()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);
		_ = await ApplyAsync(connection, produced, ["bruxelles"], Today);
		var disabled = produced[0].Key;
		var retired = produced[1].Key;
		await DisableAsync(connection, disabled);
		_ = await ApplyAsync(connection, [produced[0]], ["bruxelles"], Today.AddDays(1));

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var store = new AvailabilitySegmentStore(context);

		(await store.ExistsAsync(disabled, CancellationToken.None)).Should().BeTrue();
		(await store.ExistsAsync(retired, CancellationToken.None)).Should().BeTrue("a retired key resolves for 30 days");
		(await store.ExistsAsync("0000000000000000", CancellationToken.None)).Should().BeFalse();
		(await store.ReadPublishableAsync(CancellationToken.None)).Should().BeEmpty("the one active segment is disabled and the other is retired");
	}

	/// <summary>
	/// Verifies that an area code that is not valid is refused with an argument exception instead of being read as a value that is not there.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadPublishedZoneSurfaces_WithAnInvalidAreaCode_ShouldThrowAnArgumentException()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		using var context = ParkingDataTestSupport.CreateContext(connection);

		var act = async () => await new AvailabilitySegmentStore(context).ReadPublishedZoneSurfacesAsync("Not A Code!", CancellationToken.None).ConfigureAwait(false);

		_ = await act.Should().ThrowAsync<ArgumentException>();
	}
	#endregion

	#region Zone Tests
	/// <summary>
	/// Verifies that the zones that the reader answers carry the key of their segment, and none before the segments are built.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadZoneSurfaces_BeforeAndAfterTheRebuild_ShouldCarryTheKeyOfTheSegmentOnlyAfter()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var before = await ReadZonesAsync(connection, new DataQuery());
		var produced = await BuildAsync(connection, []);
		_ = await ApplyAsync(connection, produced, ["bruxelles"], Today);

		var after = await ReadZonesAsync(connection, new DataQuery());

		before.Rows.Select(zone => zone.Segment).Should().OnlyContain(segment => segment == null);
		after.Rows.Select(zone => zone.Id).Should().Equal("inside", "outside");
		after.Rows.Select(zone => zone.Segment).Should().BeEquivalentTo(produced.Select(segment => segment.Key));
		after.Rows.Select(zone => zone.Segment).Should().OnlyHaveUniqueItems();
	}

	/// <summary>
	/// Verifies that a box keeps the key of the surfaces inside it, and that a retired segment is never given to a surface.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadZoneSurfaces_WithABoxAndARetiredSegment_ShouldGiveTheKeyOfActiveSegmentsOnly()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var produced = await BuildAsync(connection, []);
		_ = await ApplyAsync(connection, produced, ["bruxelles"], Today);
		var inside = produced.Single(segment => string.Equals(segment.FrenchStreet, "Zone inside", StringComparison.Ordinal));

		var boxed = await ReadZonesAsync(connection, new DataQuery(Box: ParkingDataRows.Box));
		_ = await ApplyAsync(connection, [.. produced.Where(segment => !string.Equals(segment.Key, inside.Key, StringComparison.Ordinal))], ["bruxelles"], Today);
		var retired = await ReadZonesAsync(connection, new DataQuery());

		boxed.Rows.Should().ContainSingle().Which.Segment.Should().Be(inside.Key);
		retired.Rows.Single(zone => string.Equals(zone.Id, "inside", StringComparison.Ordinal)).Segment.Should().BeNull();
		retired.Rows.Single(zone => string.Equals(zone.Id, "outside", StringComparison.Ordinal)).Segment.Should().NotBeNull();
	}
	#endregion

	#region Overlap Tests
	/// <summary>
	/// Verifies that when two active segments of the street hold the point of a surface, the one that shares more of the surface wins
	/// whatever its key, and that segments with the same overlap are told apart by the lower key.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadZoneSurfaces_WithOverlappingSegments_ShouldTakeTheLargestOverlapThenTheLowestKey()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var surface = (await ReadSurfacesAsync(connection)).Single().Surfaces.Single(zone => string.Equals(zone.Id, "inside", StringComparison.Ordinal));
		var bounds = surface.Bounds;
		var centre = new MercatorPoint((bounds.MinX + bounds.MaxX) / 2, (bounds.MinY + bounds.MaxY) / 2);
		var small = new SurfaceShape([[[new(centre.X - 1, centre.Y - 1), new(centre.X + 1, centre.Y - 1), new(centre.X + 1, centre.Y + 1), new(centre.X - 1, centre.Y + 1), new(centre.X - 1, centre.Y - 1)]]]);
		_ = await ApplyAsync(connection, [Segment("0000000000000001", small), Segment("ffffffffffffffff", surface.Shape)], ["bruxelles"], Today);

		var largest = await ReadZonesAsync(connection, new DataQuery());
		_ = await ApplyAsync(connection, [Segment("0000000000000001", surface.Shape), Segment("0000000000000002", surface.Shape), Segment("ffffffffffffffff", small)], ["bruxelles"], Today);
		var tie = await ReadZonesAsync(connection, new DataQuery());

		largest.Rows.Single(zone => string.Equals(zone.Id, "inside", StringComparison.Ordinal)).Segment.Should().Be("ffffffffffffffff");
		tie.Rows.Single(zone => string.Equals(zone.Id, "inside", StringComparison.Ordinal)).Segment.Should().Be("0000000000000001");
	}

	/// <summary>
	/// Verifies that a segment made of polygons that share an edge, as the surfaces of a street do, still gives its key: the whole
	/// multi-polygon is not a valid geometry, so the point test is made on each polygon.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadZoneSurfaces_WithASegmentOfAbuttingPolygons_ShouldStillGiveItsKey()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await PublishZonesAsync(connection);
		var surface = (await ReadSurfacesAsync(connection)).Single().Surfaces.Single(zone => string.Equals(zone.Id, "inside", StringComparison.Ordinal));
		var bounds = surface.Bounds;
		var middle = (bounds.MinX + bounds.MaxX) / 2;
		SurfaceShape abutting = new([
			[[new(bounds.MinX, bounds.MinY), new(middle, bounds.MinY), new(middle, bounds.MaxY), new(bounds.MinX, bounds.MaxY), new(bounds.MinX, bounds.MinY)]],
			[[new(middle, bounds.MinY), new(bounds.MaxX, bounds.MinY), new(bounds.MaxX, bounds.MaxY), new(middle, bounds.MaxY), new(middle, bounds.MinY)]],
		]);
		_ = await ApplyAsync(connection, [Segment("0000000000000001", abutting)], ["bruxelles"], Today);

		var read = await ReadZonesAsync(connection, new DataQuery());

		read.Rows.Single(zone => string.Equals(zone.Id, "inside", StringComparison.Ordinal)).Segment.Should().Be("0000000000000001");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a segment of the street of the surface "inside" in the area bruxelles.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="shape">The shape.</param>
	/// <returns>The segment.</returns>
	private static AvailabilitySegment Segment(string key, SurfaceShape shape)
	{
		return new AvailabilitySegment(key, "bruxelles", "Zone inside", "Zone inside", shape);
	}

	/// <summary>
	/// Publishes a zones snapshot of the area bruxelles with the surfaces inside and outside the box.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	private static async Task PublishZonesAsync(string connection)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1).ConfigureAwait(false);
		using (var staging = ParkingDataTestSupport.CreateContext(connection))
		{
			_ = await new SnapshotRowStager(staging).StageZoneSurfacesAsync(
				snapshot.Id,
				ParkingDataRows.Stream([ParkingDataRows.Zone("inside", ParkingDataRows.Inside), ParkingDataRows.Zone("outside", ParkingDataRows.Outside)])).ConfigureAwait(false);
		}

		var area = ParkingDataRows.AreaServing(snapshot.Source);
		area.PublishDataset(snapshot.Source, snapshot.Id, snapshot.RowCount, snapshot.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new CoverageAreaRepository(context).AddAsync(area).ConfigureAwait(false);
		_ = await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the surfaces of the published zones through the store.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <returns>The surfaces of each area.</returns>
	private static async Task<IReadOnlyList<AreaZoneSurfaces>> ReadSurfacesAsync(string connection)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new AvailabilitySegmentStore(context).ReadPublishedZoneSurfacesAsync(null, CancellationToken.None).ConfigureAwait(false);
	}

	/// <summary>
	/// Builds the segments of the published surfaces.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="previous">The segments built earlier.</param>
	/// <returns>The segments, one per street, in street order.</returns>
	private static async Task<IReadOnlyList<AvailabilitySegment>> BuildAsync(string connection, IReadOnlyList<AvailabilitySegment> previous)
	{
		var areas = await ReadSurfacesAsync(connection).ConfigureAwait(false);
		return [.. areas.SelectMany(area => SegmentBuilder.Build(area.AreaCode, area.Surfaces, previous))];
	}

	/// <summary>
	/// Writes a rebuild through the store.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="produced">The segments produced.</param>
	/// <param name="areas">The areas rebuilt.</param>
	/// <param name="today">The day of the rebuild.</param>
	/// <returns>The counts of the store.</returns>
	private static async Task<SegmentRebuildCounts> ApplyAsync(string connection, IReadOnlyList<AvailabilitySegment> produced, string[] areas, DateOnly today)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new AvailabilitySegmentStore(context).ApplyAsync(new SegmentChanges(produced, areas, today, today.AddDays(-30)), CancellationToken.None).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the stored rows as they are, retired ones included.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <returns>The rows.</returns>
	private static async Task<List<AvailabilitySegmentRow>> ReadRowsAsync(string connection)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await context.Set<AvailabilitySegmentRow>().AsNoTracking().OrderBy(row => row.Key).ToListAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Switches a segment off, as an operator would.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="key">The key of the segment.</param>
	/// <returns>A task that completes when the row is updated.</returns>
	private static async Task DisableAsync(string connection, string key)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		_ = await context.Database.ExecuteSqlAsync($"UPDATE availability_segments SET enabled = false WHERE segment_key = {key}").ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the published zones through the reader that answers <c>GET /zones</c>.
	/// </summary>
	/// <param name="connection">The connection string of the database.</param>
	/// <param name="query">The query.</param>
	/// <returns>The rows.</returns>
	private static async Task<PublishedRows<Domain.Features.Zones.ValueObjects.Surfaces.ZoneSurface>> ReadZonesAsync(string connection, DataQuery query)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new PublishedDataReader(context).ReadZoneSurfacesAsync(query).ConfigureAwait(false);
	}
	#endregion
}
