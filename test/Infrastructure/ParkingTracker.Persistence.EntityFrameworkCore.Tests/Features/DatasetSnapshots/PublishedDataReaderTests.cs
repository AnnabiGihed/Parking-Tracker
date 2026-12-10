using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="PublishedDataReader"/> on a real PostGIS server (ADR-0025): a read returns the rows of the
///              published snapshot only, with the moment it was verified; a staged snapshot, a superseded one and an area without a
///              dataset give nothing; the area code narrows the read; and a bounding box in EPSG:4326 keeps what intersects it
///              through <c>ST_Intersects</c> while the tables without geometry ignore it.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class PublishedDataReaderTests
{
	#region Static Instances
	/// <summary>
	/// A box that holds none of the sample positions.
	/// </summary>
	private static readonly GeoBox FarBox = new(40, 0, 41, 1);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedDataReaderTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public PublishedDataReaderTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that only the rows of the published snapshot are read, with the moment it was verified, while a staged snapshot of the
	/// same source stays invisible.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_WithAPublishedAndAStagedSnapshot_ShouldReturnThePublishedRowsOnly()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var published = await StageSpacesAsync(connection, 1, 11);
		await StageSpacesAsync(connection, 2, 22);
		await PublishFirstAsync(connection, published);

		var result = await ReadSpacesAsync(connection, new DataQuery());

		result.Rows.Should().ContainSingle().Which.ReservationType.Should().Be(11);
		var source = result.Sources.Should().ContainSingle().Which;
		source.Area.Value.Should().Be("bruxelles");
		source.SnapshotId.Should().Be(published.Id);
		source.VerifiedAtUtc.Should().Be(ParkingDataTestSupport.Start.UtcDateTime);
	}

	/// <summary>
	/// Verifies that a new publication replaces the rows and the verification moment, so the superseded snapshot is invisible.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_AfterANewPublication_ShouldReturnTheNewSnapshotOnly()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var first = await StageSpacesAsync(connection, 1, 11);
		var second = await StageSpacesAsync(connection, 2, 22);
		await PublishFirstAsync(connection, first);
		await PublishAgainAsync(connection, second, ParkingDataTestSupport.Start.AddDays(1));

		var result = await ReadSpacesAsync(connection, new DataQuery());

		result.Rows.Should().ContainSingle().Which.ReservationType.Should().Be(22);
		var source = result.Sources.Should().ContainSingle().Which;
		source.SnapshotId.Should().Be(second.Id);
		source.VerifiedAtUtc.Should().Be(ParkingDataTestSupport.Start.AddDays(1).UtcDateTime);
	}

	/// <summary>
	/// Verifies that a publication between the two statements of a read cannot mix snapshots: the sources are read first, and the
	/// rows are those of exactly the snapshots the sources name.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_WithAPublicationBetweenItsStatements_ShouldReturnOneSnapshotOnly()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var first = await StageSpacesAsync(connection, 1, 11);
		var second = await StageSpacesAsync(connection, 2, 22);
		await PublishFirstAsync(connection, first);
		var interceptor = new PublishAfterFirstStatement(() => PublishAgainAsync(connection, second, ParkingDataTestSupport.Start.AddDays(1)));
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>()
			.UseNpgsql(connection, npgsql => npgsql.UseNetTopologySuite())
			.AddInterceptors(interceptor)
			.Options;
		using var context = new ParkingDataDbContext(options);

		var result = await new PublishedDataReader(context).ReadReservedSpacesAsync(new DataQuery());

		interceptor.Fired.Should().BeTrue("the second publication happened between the statements");
		result.Rows.Should().ContainSingle().Which.ReservationType.Should().Be(11);
		result.Sources.Should().ContainSingle().Which.SnapshotId.Should().Be(first.Id);
		(await ReadSpacesAsync(connection, new DataQuery())).Rows.Should().ContainSingle().Which.ReservationType.Should().Be(22);
	}

	/// <summary>
	/// Verifies that rows of a snapshot that nothing was published for are not served, and that the caller can tell that from an
	/// empty dataset.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_WithNothingPublished_ShouldReturnNoRowsAndNoSource()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await StageSpacesAsync(connection, 1, 11);

		var result = await ReadSpacesAsync(connection, new DataQuery());

		result.Rows.Should().BeEmpty();
		result.Sources.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a published snapshot without rows is a source with no rows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_OfAnEmptyPublishedSnapshot_ShouldReturnTheSourceWithNoRows()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, 1);
		await PublishFirstAsync(connection, snapshot);

		var result = await ReadSpacesAsync(connection, new DataQuery());

		result.Rows.Should().BeEmpty();
		result.Sources.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that the area code narrows the read to the datasets of that area.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_ByAreaCode_ShouldKeepTheRowsOfThatAreaOnly()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await StageSpacesAsync(connection, 1, 11);
		await PublishFirstAsync(connection, snapshot);

		var same = await ReadSpacesAsync(connection, new DataQuery(AreaCode.Create("bruxelles").Value));
		var other = await ReadSpacesAsync(connection, new DataQuery(AreaCode.Create("ixelles").Value));

		same.Rows.Should().HaveCount(1);
		other.Rows.Should().BeEmpty();
		other.Sources.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies the row limit: more rows than the limit are reported as exceeded with the limit's rows only, exactly the limit is not
	/// exceeded, and no limit reads everything.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_WithARowLimit_ShouldReportWhenThereAreMoreRowsThanTheLimit()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, 1);
		await StageAsync(connection, context => new SnapshotRowStager(context).StageReservedSpacesAsync(snapshot.Id, ParkingDataRows.Stream([ParkingDataRows.Space(ParkingDataRows.Inside, 1), ParkingDataRows.Space(ParkingDataRows.Inside, 2), ParkingDataRows.Space(ParkingDataRows.Inside, 3)])));
		await PublishFirstAsync(connection, snapshot);

		var over = await ReadSpacesAsync(connection, new DataQuery(RowLimit: 2));
		var exact = await ReadSpacesAsync(connection, new DataQuery(RowLimit: 3));
		var unlimited = await ReadSpacesAsync(connection, new DataQuery());

		over.Exceeded.Should().BeTrue();
		over.Rows.Select(row => row.ReservationType).Should().Equal(1, 2);
		exact.Exceeded.Should().BeFalse();
		exact.Rows.Should().HaveCount(3);
		unlimited.Exceeded.Should().BeFalse();
		unlimited.Rows.Should().HaveCount(3);
	}
	#endregion

	#region Spatial Tests
	/// <summary>
	/// Verifies that a box around one point keeps the point inside and drops the point outside.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_OfPointsWithABox_ShouldKeepThePointsInsideIt()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, 1);
		await StageAsync(connection, context => new SnapshotRowStager(context).StageReservedSpacesAsync(snapshot.Id, ParkingDataRows.Stream([ParkingDataRows.Space(ParkingDataRows.Inside, 1), ParkingDataRows.Space(ParkingDataRows.Outside, 2)])));
		await PublishFirstAsync(connection, snapshot);

		var inside = await ReadSpacesAsync(connection, new DataQuery(Box: ParkingDataRows.Box));
		var far = await ReadSpacesAsync(connection, new DataQuery(Box: FarBox));

		inside.Rows.Should().ContainSingle().Which.ReservationType.Should().Be(1);
		far.Rows.Should().BeEmpty();
		far.Sources.Should().ContainSingle("a box that misses everything still reads a published dataset");
	}

	/// <summary>
	/// Verifies that a box keeps the surfaces that intersect it, even when only a corner of the surface does.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_OfSurfacesWithABox_ShouldKeepTheSurfacesThatIntersectIt()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);
		var edge = new GeoPoint(ParkingDataRows.Box.North + 0.0005, ParkingDataRows.Box.East + 0.0005);
		await StageAsync(
			connection,
			context => new SnapshotRowStager(context).StageZoneSurfacesAsync(
				snapshot.Id,
				ParkingDataRows.Stream([ParkingDataRows.Zone("inside", ParkingDataRows.Inside), ParkingDataRows.Zone("outside", ParkingDataRows.Outside), ParkingDataRows.Zone("corner", edge)])));
		await PublishFirstAsync(connection, snapshot);

		var result = await ReadAsync(connection, (reader, query) => reader.ReadZoneSurfacesAsync(query), new DataQuery(Box: ParkingDataRows.Box));

		result.Rows.Select(zone => zone.Id).Should().Equal("inside", "corner");
	}

	/// <summary>
	/// Verifies that the roadworks of the region are filtered by the box through their geometry, points and surfaces alike.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_OfWorksWithABox_ShouldKeepThoseThatIntersectIt()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Works, 1, AreaCode.Region);
		await StageAsync(
			connection,
			context => new SnapshotRowStager(context).StageWorksAsync(
				snapshot.Id,
				ParkingDataRows.Stream([ParkingDataRows.WorkAt("near", ParkingDataRows.Inside), ParkingDataRows.EventOn("nearby event", ParkingDataRows.Inside), ParkingDataRows.WorkAt("far", ParkingDataRows.Outside)])));
		await PublishFirstAsync(connection, snapshot);

		var result = await ReadAsync(connection, (reader, query) => reader.ReadWorksAsync(query), new DataQuery(Box: ParkingDataRows.Box));

		result.Rows.Select(entry => entry.Item.Title).Should().Equal("near", "nearby event");
	}

	/// <summary>
	/// Verifies that the tables without geometry are read whole, whatever the box.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_OfParkingRulesWithABox_ShouldIgnoreTheBox()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Rules, 1, AreaCode.Region);
		await StageAsync(connection, context => new SnapshotRowStager(context).StageParkingRulesAsync(snapshot.Id, ParkingDataRows.Stream([ParkingDataRows.Rule("A1"), ParkingDataRows.Rule("B2")])));
		await PublishFirstAsync(connection, snapshot);

		var result = await ReadAsync(connection, (reader, query) => reader.ReadParkingRulesAsync(query), new DataQuery(Box: FarBox));

		result.Rows.Should().HaveCount(2);
	}
	#endregion

	#region Touched Area Tests
	/// <summary>
	/// Verifies that a box inside one outline touches that area only, and the outlines dataset is returned with the verification moment.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadTouchedAreas_BoxInsideOneArea_ShouldTouchThatAreaOnly()
	{
		var connection = await PublishOutlinesAsync();

		var touched = await ReadTouchedAsync(connection, BoxAt(-1000, 0));

		touched.Areas.Select(area => area.Value).Should().Equal("ixelles");
		var outlines = touched.Outlines.Should().NotBeNull().And.Subject.As<PublishedSource>();
		outlines.Area.Should().Be(AreaCode.Region);
		outlines.VerifiedAtUtc.Should().Be(ParkingDataTestSupport.Start.UtcDateTime);
	}

	/// <summary>
	/// Verifies that a box on the border of two outlines touches both, ordered by code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadTouchedAreas_BoxOnTheBorder_ShouldTouchBothAreas()
	{
		var connection = await PublishOutlinesAsync();

		var touched = await ReadTouchedAsync(connection, BoxAt(0, 0));

		touched.Areas.Select(area => area.Value).Should().Equal("bruxelles", "ixelles");
	}

	/// <summary>
	/// Verifies that a box outside the region touches no area but still reports the outlines dataset.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadTouchedAreas_BoxOutsideTheRegion_ShouldTouchNoArea()
	{
		var connection = await PublishOutlinesAsync();

		var touched = await ReadTouchedAsync(connection, ParkingDataRows.Box with { South = 40, North = 40.001, West = 0, East = 0.001 });

		touched.Areas.Should().BeEmpty();
		touched.Outlines.Should().NotBeNull();
	}

	/// <summary>
	/// Verifies the buffer of 50 metres: a box 47 projected metres past the border (about 30 metres on the ground) still touches the
	/// area, and a box 250 projected metres past it does not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadTouchedAreas_BoxJustPastTheBorder_ShouldTouchOnlyWithinFiftyMetres()
	{
		var connection = await PublishOutlinesAsync();

		var near = await ReadTouchedAsync(connection, BoxAt(-2100, 0));
		var far = await ReadTouchedAsync(connection, BoxAt(-2300, 0));

		near.Areas.Select(area => area.Value).Should().Equal("ixelles");
		far.Areas.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that without published outlines the read answers no outlines and no area.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReadTouchedAreas_WithoutPublishedOutlines_ShouldAnswerNoOutlinesAndNoArea()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var staged = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.AreaOutlines, 1, AreaCode.Region);
		await StageAsync(connection, context => new SnapshotRowStager(context).StageAreaOutlinesAsync(staged.Id, ParkingDataRows.Stream([ParkingDataRows.Outline("ixelles", "21009", -1000, -1000, 0, 1000)])));

		var touched = await ReadTouchedAsync(connection, BoxAt(-500, 0));

		touched.Outlines.Should().BeNull();
		touched.Areas.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a read with the areas of a query reads only the datasets of those areas, and that an empty list reads none.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_WithTheAreasOfAQuery_ShouldReadOnlyThoseAreas()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await StageSpacesAsync(connection, 1, 11);
		await PublishFirstAsync(connection, snapshot);

		var listed = await ReadSpacesAsync(connection, new DataQuery(Areas: [AreaCode.Create("ixelles").Value, AreaCode.Create("bruxelles").Value]));
		var other = await ReadSpacesAsync(connection, new DataQuery(Areas: [AreaCode.Create("ixelles").Value]));
		var none = await ReadSpacesAsync(connection, new DataQuery(Areas: []));

		listed.Rows.Should().HaveCount(1);
		listed.Sources.Should().ContainSingle();
		other.Rows.Should().BeEmpty();
		other.Sources.Should().BeEmpty();
		none.Rows.Should().BeEmpty();
		none.Sources.Should().BeEmpty();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Publishes the outlines of two adjacent municipalities of the region: Ixelles from 2000 projected metres west of the origin
	/// (the position of <see cref="ParkingDataRows.Inside"/>) to the origin, and Bruxelles from the origin to 2000 metres east, both
	/// 2000 metres tall, sharing the border at the origin.
	/// </summary>
	/// <returns>The connection string of the database.</returns>
	private async Task<string> PublishOutlinesAsync()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server).ConfigureAwait(false);
		var origin = WebMercator.ToMercator(ParkingDataRows.Inside);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.AreaOutlines, 1, AreaCode.Region).ConfigureAwait(false);
		await StageAsync(
			connection,
			context => new SnapshotRowStager(context).StageAreaOutlinesAsync(
				snapshot.Id,
				ParkingDataRows.Stream([
					ParkingDataRows.Outline("ixelles", "21009", origin.X - 2000, origin.Y - 1000, origin.X, origin.Y + 1000),
					ParkingDataRows.Outline("bruxelles", "21004", origin.X, origin.Y - 1000, origin.X + 2000, origin.Y + 1000),
				]))).ConfigureAwait(false);
		await PublishFirstAsync(connection, snapshot).ConfigureAwait(false);
		return connection;
	}

	/// <summary>
	/// Makes a small box around a position given as projected metres east and north of <see cref="ParkingDataRows.Inside"/>: about
	/// 50 projected metres each way.
	/// </summary>
	/// <param name="eastMetres">Projected metres east of the origin.</param>
	/// <param name="northMetres">Projected metres north of the origin.</param>
	/// <returns>The box.</returns>
	private static GeoBox BoxAt(double eastMetres, double northMetres)
	{
		var origin = WebMercator.ToMercator(ParkingDataRows.Inside);
		var centre = WebMercator.ToGeo(new MercatorPoint(origin.X + eastMetres, origin.Y + northMetres));
		return GeoBox.Around(centre, 0.0003);
	}

	/// <summary>
	/// Reads the touched areas with a reader on a context of its own.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="box">The box.</param>
	/// <returns>The touched areas.</returns>
	private static async Task<TouchedAreas> ReadTouchedAsync(string connection, GeoBox box)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new PublishedDataReader(context).ReadTouchedAreasAsync(box).ConfigureAwait(false);
	}

	/// <summary>
	/// Saves a staged snapshot of the spaces source and copies one space with the given reservation type into it.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="seed">A number that makes the snapshot differ from another's.</param>
	/// <param name="reservation">The reservation type of the space, to tell the snapshots apart.</param>
	/// <returns>The snapshot.</returns>
	private static async Task<DatasetSnapshot> StageSpacesAsync(string connection, byte seed, int reservation)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Spaces, seed).ConfigureAwait(false);
		await StageAsync(connection, context => new SnapshotRowStager(context).StageReservedSpacesAsync(snapshot.Id, ParkingDataRows.Stream([ParkingDataRows.Space(ParkingDataRows.Inside, reservation)]))).ConfigureAwait(false);
		return snapshot;
	}

	/// <summary>
	/// Runs a copy in a context of its own.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="copy">Starts the copy on the context.</param>
	/// <returns>A task that completes when the copy has run.</returns>
	private static async Task StageAsync(string connection, Func<ParkingDataDbContext, Task<StagedRows>> copy)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		_ = await copy(context).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates the area that serves the snapshot's source and publishes the snapshot on it.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="snapshot">The snapshot.</param>
	/// <returns>A task that completes when the dataset is saved.</returns>
	private static async Task PublishFirstAsync(string connection, DatasetSnapshot snapshot)
	{
		var area = ParkingDataRows.AreaServing(snapshot.Source);
		area.PublishDataset(snapshot.Source, snapshot.Id, snapshot.RowCount, snapshot.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new CoverageAreaRepository(context).AddAsync(area).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Publishes another snapshot of the same source on the saved area.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="snapshot">The snapshot.</param>
	/// <param name="verifiedAt">When the snapshot was verified.</param>
	/// <returns>A task that completes when the dataset is saved.</returns>
	private static async Task PublishAgainAsync(string connection, DatasetSnapshot snapshot, DateTimeOffset verifiedAt)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var area = await new CoverageAreaRepository(context).FindByCodeAsync(ParkingDataRows.AreaOf(snapshot.Source)).ConfigureAwait(false);
		area!.PublishDataset(snapshot.Source, snapshot.Id, snapshot.RowCount, snapshot.ContentHash, PublicationGuard.Default, verifiedAt).IsSuccess.Should().BeTrue();
		await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the reserved spaces with a reader on a context of its own.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="query">The query.</param>
	/// <returns>The spaces and their datasets.</returns>
	private static Task<PublishedRows<ReservedSpace>> ReadSpacesAsync(string connection, DataQuery query)
	{
		return ReadAsync(connection, (reader, request) => reader.ReadReservedSpacesAsync(request), query);
	}

	/// <summary>
	/// Reads with a reader on a context of its own.
	/// </summary>
	/// <typeparam name="T">The row type.</typeparam>
	/// <param name="connection">The connection string.</param>
	/// <param name="read">Calls the reader method.</param>
	/// <param name="query">The query.</param>
	/// <returns>The rows and their datasets.</returns>
	private static async Task<PublishedRows<T>> ReadAsync<T>(string connection, Func<PublishedDataReader, DataQuery, Task<PublishedRows<T>>> read, DataQuery query)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await read(new PublishedDataReader(context), query).ConfigureAwait(false);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Runs an action once, right after the first statement of a context has been executed, as a publication by another host would.
	/// </summary>
	private sealed class PublishAfterFirstStatement : DbCommandInterceptor
	{
		#region Fields
		/// <summary>
		/// The action to run.
		/// </summary>
		private readonly Func<Task> action;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="PublishAfterFirstStatement"/> class.
		/// </summary>
		/// <param name="action">The action to run once.</param>
		public PublishAfterFirstStatement(Func<Task> action)
		{
			this.action = action;
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets a value indicating whether the action has run.
		/// </summary>
		public bool Fired { get; private set; }
		#endregion

		#region Public Methods
		/// <inheritdoc />
		public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
		{
			if (!Fired)
			{
				Fired = true;
				await action().ConfigureAwait(false);
			}

			return result;
		}
		#endregion
	}
	#endregion
}
