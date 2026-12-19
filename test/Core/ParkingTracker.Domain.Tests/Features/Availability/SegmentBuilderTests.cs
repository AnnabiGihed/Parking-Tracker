using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SegmentBuilder"/>: surfaces of one street join into blocks of about 100 to 200 m, measured as
///              the extent of street covered so that both sides count once; a piece under 50 m joins its neighbour; keys are
///              deterministic, a block that moved by 20 m or less keeps its key, and a key of an earlier segment, retired or not, is
///              never given to another block.
/// </summary>
public sealed class SegmentBuilderTests
{
	#region Constants
	/// <summary>
	/// The area of every test.
	/// </summary>
	private const string Area = "ixelles";

	/// <summary>
	/// The street of most tests.
	/// </summary>
	private const string Street = "Rue Faider";
	#endregion

	#region Joining Tests
	/// <summary>
	/// Verifies that small surfaces of one street join into blocks that cover 100 to 200 m each, and that no surface is lost.
	/// </summary>
	[Fact]
	public void Build_SmallSurfacesOfOneStreet_ShouldJoinIntoBlocksOfOneToTwoHundredMetres()
	{
		var surfaces = StreetSurfaces.Street(Street, 40, 10);

		var segments = SegmentBuilder.Build(Area, surfaces, []);

		segments.Should().HaveCount(3);
		segments.Select(Extent).Should().OnlyContain(extent => extent >= 100 && extent <= 200);
		segments.Sum(segment => segment.Shape.Polygons.Count).Should().Be(10);
	}

	/// <summary>
	/// Verifies that surfaces of two streets, or of the same street name in another area, never share a block.
	/// </summary>
	[Fact]
	public void Build_TwoStreets_ShouldMakeBlocksOfEachStreetOnly()
	{
		var surfaces = StreetSurfaces.Street(Street, 40, 4).Concat(StreetSurfaces.Street("Rue du Bailli", 40, 4)).ToList();

		var segments = SegmentBuilder.Build(Area, surfaces, []);

		segments.Select(segment => segment.FrenchStreet).Should().BeEquivalentTo(Street, "Rue du Bailli");
		SegmentBuilder.Build("uccle", surfaces, []).Select(segment => segment.Key).Should().NotIntersectWith(segments.Select(segment => segment.Key));
	}

	/// <summary>
	/// Verifies that the surfaces on both sides of a street land in the same block and count once: eight surfaces of 30 m, four on
	/// each side of 120 m of street, make one block, where counting the kerb of both sides would make two.
	/// </summary>
	[Fact]
	public void Build_SurfacesOnBothSidesOfAStretch_ShouldFallInTheSameBlockAndCountOnce()
	{
		var surfaces = StreetSurfaces.Street(Street, 30, 4, bothSides: true);

		var segments = SegmentBuilder.Build(Area, surfaces, []);

		segments.Should().ContainSingle();
		segments[0].Shape.Polygons.Should().HaveCount(8);
		Extent(segments[0]).Should().BeInRange(120, 125);
	}

	/// <summary>
	/// Verifies that on a long street with a surface on each side every block covers 50 to 200 m of street and holds both sides.
	/// </summary>
	[Fact]
	public void Build_LongStreetWithBothSides_ShouldMakeBlocksOfFiftyToTwoHundredMetresOfStreet()
	{
		var surfaces = StreetSurfaces.Street(Street, 30, 12, bothSides: true);

		var segments = SegmentBuilder.Build(Area, surfaces, []);

		segments.Should().HaveCountGreaterThanOrEqualTo(2).And.HaveCountLessThanOrEqualTo(4);
		segments.Select(Extent).Should().OnlyContain(extent => extent >= 50 && extent <= 200);
		segments.Should().OnlyContain(segment => segment.Shape.Polygons.Count % 2 == 0, "each stretch brings its two sides together");
		segments.Sum(segment => segment.Shape.Polygons.Count).Should().Be(24);
	}

	/// <summary>
	/// Verifies that a street shorter than 50 m is one block of its own.
	/// </summary>
	[Fact]
	public void Build_StreetUnderFiftyMetres_ShouldBeOneBlock()
	{
		var segments = SegmentBuilder.Build(Area, [StreetSurfaces.Piece(Street, 0, 30)], []);

		segments.Should().ContainSingle();
	}
	#endregion

	#region Short Piece Tests
	/// <summary>
	/// Verifies that a last piece under 50 m joins the block before it instead of making a block of its own.
	/// </summary>
	[Fact]
	public void Build_LastPieceUnderFiftyMetres_ShouldJoinTheBlockBefore()
	{
		var surfaces = new[] { StreetSurfaces.Piece(Street, 0, 100), StreetSurfaces.Piece(Street, 100, 100), StreetSurfaces.Piece(Street, 200, 30) };

		var segments = SegmentBuilder.Build(Area, surfaces, []);

		segments.Should().HaveCount(2);
		segments[1].Shape.Polygons.Should().HaveCount(2, "the 30 m piece joined the second block");
	}

	/// <summary>
	/// Verifies that a piece under 50 m joins its neighbour even when the block then goes past 200 m, because a surface is never cut.
	/// </summary>
	[Fact]
	public void Build_ShortPieceBeforeALongOne_ShouldJoinItEvenPastTheMaximum()
	{
		var surfaces = new[] { StreetSurfaces.Piece(Street, 0, 30), StreetSurfaces.Piece(Street, 30, 190) };

		var segments = SegmentBuilder.Build(Area, surfaces, []);

		segments.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that two pieces that would reach 210 m together stay in two blocks.
	/// </summary>
	[Fact]
	public void Build_BlockThatWouldPassTheMaximum_ShouldStartANewBlock()
	{
		var surfaces = new[] { StreetSurfaces.Piece(Street, 0, 60), StreetSurfaces.Piece(Street, 60, 150) };

		SegmentBuilder.Build(Area, surfaces, []).Should().HaveCount(2);
	}

	/// <summary>
	/// Verifies that one surface longer than 200 m is a block of its own, since it cannot be split.
	/// </summary>
	[Fact]
	public void Build_SingleSurfaceOverTheMaximum_ShouldBeABlockOfItsOwn()
	{
		SegmentBuilder.Build(Area, [StreetSurfaces.Piece(Street, 0, 250)], []).Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a surface without a street name is skipped.
	/// </summary>
	[Fact]
	public void Build_SurfaceWithoutAStreetName_ShouldBeSkipped()
	{
		var nameless = StreetSurfaces.Piece(" ", 0, 80);

		SegmentBuilder.Build(Area, [nameless], []).Should().BeEmpty();
	}
	#endregion

	#region Key Tests
	/// <summary>
	/// Verifies that the keys do not depend on the order of the input or on the identifiers of the surfaces.
	/// </summary>
	[Fact]
	public void Build_SameSurfacesInAnotherOrder_ShouldGiveTheSameKeysAndBlocks()
	{
		var surfaces = StreetSurfaces.Street(Street, 40, 10, bothSides: true);

		var first = SegmentBuilder.Build(Area, surfaces, []);
		var second = SegmentBuilder.Build(Area, [.. surfaces.Reverse()], []);

		second.Select(segment => (segment.Key, segment.Bounds)).Should().Equal(first.Select(segment => (segment.Key, segment.Bounds)));
	}

	/// <summary>
	/// Verifies that every key is distinct, short and hexadecimal.
	/// </summary>
	[Fact]
	public void Build_SeveralBlocks_ShouldGiveDistinctKeys()
	{
		var segments = SegmentBuilder.Build(Area, StreetSurfaces.Street(Street, 100, 8), []);

		segments.Select(segment => segment.Key).Should().OnlyHaveUniqueItems().And.OnlyContain(key => key.Length == SegmentKey.Length);
	}

	/// <summary>
	/// Verifies that a block that moved by 15 m, as when upstream redraws the street, keeps its key.
	/// </summary>
	[Fact]
	public void Build_BlocksMovedByFifteenMetres_ShouldKeepTheirKeys()
	{
		var surfaces = StreetSurfaces.Street(Street, 40, 10);
		var first = SegmentBuilder.Build(Area, surfaces, []);

		var moved = SegmentBuilder.Build(Area, StreetSurfaces.Shift(surfaces, 15), first);

		moved.Select(segment => segment.Key).Should().Equal(first.Select(segment => segment.Key));
	}

	/// <summary>
	/// Verifies that a block that moved by 30 m gets a new key and that none of the earlier keys is given again.
	/// </summary>
	[Fact]
	public void Build_BlocksMovedByThirtyMetres_ShouldGetNewKeysThatNoEarlierSegmentHeld()
	{
		var surfaces = StreetSurfaces.Street(Street, 40, 10);
		var first = SegmentBuilder.Build(Area, surfaces, []);

		var moved = SegmentBuilder.Build(Area, StreetSurfaces.Shift(surfaces, 30), first);

		moved.Should().HaveCount(first.Count);
		moved.Select(segment => segment.Key).Should().NotIntersectWith(first.Select(segment => segment.Key));
		moved.Select(segment => segment.Key).Should().OnlyHaveUniqueItems();
	}

	/// <summary>
	/// Verifies that a key of an earlier segment far away, such as a retired one, is not given to a new block, and that the build moves on to
	/// the next free ordinal.
	/// </summary>
	[Fact]
	public void Build_KeyOfAnEarlierSegmentElsewhere_ShouldNotBeGivenToANewBlock()
	{
		var street = SegmentKey.StreetOf(Street, Street);
		var elsewhere = StreetSurfaces.Shift([StreetSurfaces.Piece(Street, 0, 100)], 5000)[0].Shape;
		AvailabilitySegment[] retired =
		[
			new(SegmentKey.Create(Area, street, 1), Area, Street, Street, elsewhere),
			new(SegmentKey.Create(Area, street, 2), Area, Street, Street, elsewhere),
		];

		var segments = SegmentBuilder.Build(Area, StreetSurfaces.Street(Street, 100, 2), retired);

		segments.Select(segment => segment.Key).Should().Equal(SegmentKey.Create(Area, street, 3), SegmentKey.Create(Area, street, 4));
	}

	/// <summary>
	/// Verifies that a block does not keep the key of an earlier segment of another street, even at the same place.
	/// </summary>
	[Fact]
	public void Build_EarlierSegmentOfAnotherStreetAtTheSamePlace_ShouldNotLendItsKey()
	{
		var surface = StreetSurfaces.Piece(Street, 0, 100);
		AvailabilitySegment[] other = [new("0123456789abcdef", Area, "Rue du Bailli", "Baljuwstraat", surface.Shape)];

		var segments = SegmentBuilder.Build(Area, [surface], other);

		segments.Should().ContainSingle().Which.Key.Should().NotBe("0123456789abcdef");
	}
	#endregion

	#region Argument Tests
	/// <summary>
	/// Verifies that no surface gives no segment.
	/// </summary>
	[Fact]
	public void Build_NoSurface_ShouldGiveNoSegment()
	{
		SegmentBuilder.Build(Area, [], []).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a blank area is refused.
	/// </summary>
	[Fact]
	public void Build_BlankArea_ShouldBeRefused()
	{
		((Action)(() => SegmentBuilder.Build(" ", [], []))).Should().Throw<ArgumentException>();
	}

	/// <summary>
	/// Verifies that missing surfaces are refused.
	/// </summary>
	[Fact]
	public void Build_MissingSurfaces_ShouldBeRefused()
	{
		((Action)(() => SegmentBuilder.Build(Area, null!, []))).Should().Throw<ArgumentNullException>();
	}

	/// <summary>
	/// Verifies that a missing list of earlier segments is refused.
	/// </summary>
	[Fact]
	public void Build_MissingEarlierSegments_ShouldBeRefused()
	{
		((Action)(() => SegmentBuilder.Build(Area, [], null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Geometry Tests
	/// <summary>
	/// Verifies that two stretches of one street a kilometre apart never share a block and that each keeps its own blocks.
	/// </summary>
	[Fact]
	public void Build_TwoDisconnectedStretchesOfOneStreet_ShouldNeverJoinThemInOneBlock()
	{
		var west = StreetSurfaces.Street(Street, 40, 3);
		var east = StreetSurfaces.Shift(StreetSurfaces.Street(Street, 40, 3), 1000);

		var segments = SegmentBuilder.Build(Area, [.. west, .. east], []);

		segments.Should().HaveCount(2);
		segments.Select(Extent).Should().OnlyContain(extent => extent <= 200);
		segments.Sum(segment => segment.Shape.Polygons.Count).Should().Be(6);
		segments.Select(segment => segment.Key).Should().OnlyHaveUniqueItems();
	}

	/// <summary>
	/// Verifies that surfaces that overlap each other still all land in a block, once.
	/// </summary>
	[Fact]
	public void Build_OverlappingSurfaces_ShouldKeepEachInExactlyOneBlock()
	{
		var surfaces = new[] { StreetSurfaces.Piece(Street, 0, 80, id: "a"), StreetSurfaces.Piece(Street, 40, 80, id: "b"), StreetSurfaces.Piece(Street, 100, 80, id: "c") };

		var segments = SegmentBuilder.Build(Area, surfaces, []);

		segments.Sum(segment => segment.Shape.Polygons.Count).Should().Be(3);
		segments.Select(Extent).Should().OnlyContain(extent => extent <= 200);
	}

	/// <summary>
	/// Verifies that a surface of no length, one whose points are all the same, is skipped while its street neighbour is built.
	/// </summary>
	[Fact]
	public void Build_ZeroAreaSurface_ShouldBeSkipped()
	{
		var origin = StreetSurfaces.Piece(Street, 0, 80).Shape.Polygons[0][0][0];
		var point = new ZoneSurface("p", Street, Street, "IXELLES", 1, "IXE1", new SurfaceShape([[[origin, origin, origin, origin]]]));

		var segments = SegmentBuilder.Build(Area, [point, StreetSurfaces.Piece(Street, 0, 80)], []);

		segments.Should().ContainSingle();
		segments[0].Shape.Polygons.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a surface whose ring is empty is skipped, or refused outright, and never gives a segment.
	/// </summary>
	[Fact]
	public void Build_EmptyRing_ShouldGiveNoSegment()
	{
		var act = () => SegmentBuilder.Build(Area, [new ZoneSurface("e", Street, Street, "IXELLES", 1, "IXE1", new SurfaceShape([[[]]]))], []);

		var result = act.Should().NotThrow().Subject;

		result.Should().BeEmpty();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Measures the extent of street a segment covers.
	/// </summary>
	/// <param name="segment">The segment.</param>
	/// <returns>The extent in metres.</returns>
	private static double Extent(AvailabilitySegment segment)
	{
		return SegmentGeometry.DiameterMetres(SegmentGeometry.ConvexHull(SegmentGeometry.OuterVertices(segment.Shape)));
	}
	#endregion
}
