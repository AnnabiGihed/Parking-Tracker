using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Commands.RebuildSegments;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="RebuildAvailabilitySegmentsCommandHandler"/> with the store replaced: the segments of each area are
///              built against the segments stored for that area, the written changes carry the rebuilt areas, today and the 30-day
///              cutoff, and the counts of the store come back unchanged.
/// </summary>
public sealed class RebuildAvailabilitySegmentsCommandHandlerTests
{
	#region Handle Tests
	/// <summary>
	/// Verifies that the changes hold the segments of every published area, the rebuilt areas, today and the retirement cutoff, and that
	/// the counts of the store are returned.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_PublishedAreas_ShouldWriteTheirSegmentsWithTodayAndTheCutoff()
	{
		var store = Substitute.For<IAvailabilitySegmentStore>();
		_ = store.ReadPublishedZoneSurfacesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([new AreaZoneSurfaces("ixelles", [Surface("Rue Faider", 0)]), new AreaZoneSurfaces("uccle", [Surface("Rue Faider", 0)])]);
		_ = store.ReadSegmentsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);
		SegmentChanges? seen = null;
		var counts = new SegmentRebuildCounts(2, 1, 0);
		_ = store.ApplyAsync(Arg.Do<SegmentChanges>(changes => seen = changes), Arg.Any<CancellationToken>()).Returns(counts);
		var now = new DateTimeOffset(2026, 12, 18, 4, 40, 0, TimeSpan.Zero);

		var result = await new RebuildAvailabilitySegmentsCommandHandler(store, new FakeTimeProvider(now)).Handle(new RebuildAvailabilitySegmentsCommand(), CancellationToken.None);

		result.Value.Should().BeEquivalentTo(counts, options => options.Excluding(counted => counted.AreasKept));
		seen.Should().NotBeNull();
		seen.Produced.Select(segment => segment.AreaCode).Should().BeEquivalentTo("ixelles", "uccle");
		seen.Produced.Select(segment => segment.Key).Should().OnlyHaveUniqueItems("the area is part of the key");
		seen.RebuiltAreas.Should().Equal("ixelles", "uccle");
		seen.Today.Should().Be(new DateOnly(2026, 12, 18));
		seen.DeleteRetiredBefore.Should().Be(new DateOnly(2026, 11, 18));
	}

	/// <summary>
	/// Verifies that a segment stored for the area, retired or not, is given to the build, so its key is kept or not reused, and that the
	/// segments of another area are not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_StoredSegmentOfTheArea_ShouldKeepItsKeyWhenTheBlockDidNotMove()
	{
		var surface = Surface("Rue Faider", 0);
		var store = Substitute.For<IAvailabilitySegmentStore>();
		_ = store.ReadPublishedZoneSurfacesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([new AreaZoneSurfaces("ixelles", [surface])]);
		_ = store.ReadSegmentsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([
			new AvailabilitySegment("00000000000000aa", "ixelles", "Rue Faider", "Rue Faider", surface.Shape),
			new AvailabilitySegment("0000000000000011", "uccle", "Rue Faider", "Rue Faider", surface.Shape),
		]);
		SegmentChanges? seen = null;
		_ = store.ApplyAsync(Arg.Do<SegmentChanges>(changes => seen = changes), Arg.Any<CancellationToken>()).Returns(new SegmentRebuildCounts(1, 0, 0));

		_ = await new RebuildAvailabilitySegmentsCommandHandler(store, TimeProvider.System).Handle(new RebuildAvailabilitySegmentsCommand(), CancellationToken.None);

		seen.Should().NotBeNull();
		seen.Produced.Should().ContainSingle().Which.Key.Should().Be("00000000000000aa");
	}

	/// <summary>
	/// Verifies that without any published zones snapshot nothing is built and no area is rebuilt, so no stored segment is retired.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NoPublishedZones_ShouldRebuildNoAreaSoNothingIsRetired()
	{
		var store = Substitute.For<IAvailabilitySegmentStore>();
		_ = store.ReadPublishedZoneSurfacesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);
		_ = store.ReadSegmentsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);
		SegmentChanges? seen = null;
		_ = store.ApplyAsync(Arg.Do<SegmentChanges>(changes => seen = changes), Arg.Any<CancellationToken>()).Returns(new SegmentRebuildCounts(0, 0, 0));

		_ = await new RebuildAvailabilitySegmentsCommandHandler(store, TimeProvider.System).Handle(new RebuildAvailabilitySegmentsCommand(), CancellationToken.None);

		seen.Should().NotBeNull();
		seen.Produced.Should().BeEmpty();
		seen.RebuiltAreas.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a command for one area reads only that area, and that the counts carry no kept area when the area produced segments.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_OneArea_ShouldReadOnlyThatArea()
	{
		var store = Substitute.For<IAvailabilitySegmentStore>();
		_ = store.ReadPublishedZoneSurfacesAsync("uccle", Arg.Any<CancellationToken>()).Returns([new AreaZoneSurfaces("uccle", [Surface("Rue Faider", 0)])]);
		_ = store.ReadSegmentsAsync("uccle", Arg.Any<CancellationToken>()).Returns([]);
		SegmentChanges? seen = null;
		_ = store.ApplyAsync(Arg.Do<SegmentChanges>(changes => seen = changes), Arg.Any<CancellationToken>()).Returns(new SegmentRebuildCounts(1, 0, 0));

		var result = await new RebuildAvailabilitySegmentsCommandHandler(store, TimeProvider.System).Handle(new RebuildAvailabilitySegmentsCommand("uccle"), CancellationToken.None);

		seen.Should().NotBeNull();
		seen.RebuiltAreas.Should().Equal("uccle");
		result.Value.AreasKept.Should().BeEmpty();
		await store.DidNotReceive().ReadPublishedZoneSurfacesAsync(null, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an area whose surfaces give no segment while segments are stored is not rebuilt, so nothing of it is retired, and
	/// is reported as kept; an area without stored segments that gives none is rebuilt as before.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_AreaThatProducesNothingButHasStoredSegments_ShouldKeepItAndReportIt()
	{
		var surface = Surface("Rue Faider", 0);
		var store = Substitute.For<IAvailabilitySegmentStore>();
		_ = store.ReadPublishedZoneSurfacesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([new AreaZoneSurfaces("ixelles", []), new AreaZoneSurfaces("uccle", []), new AreaZoneSurfaces("evere", [surface])]);
		_ = store.ReadSegmentsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([new AvailabilitySegment("00000000000000aa", "ixelles", "Rue Faider", "Rue Faider", surface.Shape)]);
		SegmentChanges? seen = null;
		_ = store.ApplyAsync(Arg.Do<SegmentChanges>(changes => seen = changes), Arg.Any<CancellationToken>()).Returns(new SegmentRebuildCounts(1, 0, 0));

		var result = await new RebuildAvailabilitySegmentsCommandHandler(store, TimeProvider.System).Handle(new RebuildAvailabilitySegmentsCommand(), CancellationToken.None);

		seen.Should().NotBeNull();
		seen.RebuiltAreas.Should().Equal("uccle", "evere");
		result.Value.AreasKept.Should().Equal("ixelles");
	}

	/// <summary>
	/// Verifies that an area whose only stored segments are retired is not reported as kept: it is rebuilt, so a day of nothing does not
	/// keep it in the report for ever.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_AreaWhoseStoredSegmentsAreAllRetired_ShouldRebuildItAndNotReportItAsKept()
	{
		var surface = Surface("Rue Faider", 0);
		var store = Substitute.For<IAvailabilitySegmentStore>();
		_ = store.ReadPublishedZoneSurfacesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([new AreaZoneSurfaces("ixelles", [])]);
		_ = store.ReadSegmentsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([new AvailabilitySegment("00000000000000aa", "ixelles", "Rue Faider", "Rue Faider", surface.Shape, Retired: true)]);
		SegmentChanges? seen = null;
		_ = store.ApplyAsync(Arg.Do<SegmentChanges>(changes => seen = changes), Arg.Any<CancellationToken>()).Returns(new SegmentRebuildCounts(0, 0, 0));

		var result = await new RebuildAvailabilitySegmentsCommandHandler(store, TimeProvider.System).Handle(new RebuildAvailabilitySegmentsCommand(), CancellationToken.None);

		seen.Should().NotBeNull();
		seen.RebuiltAreas.Should().Equal("ixelles");
		result.Value.AreasKept.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the handler refuses a missing store or clock.
	/// </summary>
	[Fact]
	public void Constructor_MissingArgument_ShouldBeRefused()
	{
		((Func<object>)(() => new RebuildAvailabilitySegmentsCommandHandler(null!, TimeProvider.System))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new RebuildAvailabilitySegmentsCommandHandler(Substitute.For<IAvailabilitySegmentStore>(), null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a surface of 80 m along a street, in Web Mercator near Brussels.
	/// </summary>
	/// <param name="street">The street name, in French and Dutch.</param>
	/// <param name="startUnits">The start of the surface along the street, in Mercator units.</param>
	/// <returns>The surface.</returns>
	private static ZoneSurface Surface(string street, double startUnits)
	{
		MercatorPoint[] ring = [new(485000 + startUnits, 6590000), new(485130 + startUnits, 6590000), new(485130 + startUnits, 6590010), new(485000 + startUnits, 6590010), new(485000 + startUnits, 6590000)];
		return new ZoneSurface("1", street, street, "IXELLES", 1, "IXE1", new SurfaceShape([[ring]]));
	}
	#endregion
}
