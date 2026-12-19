using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SegmentLocator"/>: a place on a surface gives the segment of that surface, a place far from every
///              surface or a surface without a segment gives none, so that no event is sent for it.
/// </summary>
public sealed class SegmentLocatorTests
{
	#region Static Instances
	/// <summary>
	/// A place on the surface that the tests build.
	/// </summary>
	private static readonly GeoPoint OnTheStreet = ZoneBuilder.Here;
	#endregion

	#region Find Tests
	/// <summary>
	/// Verifies that a place on a surface gives the key of the segment of that surface.
	/// </summary>
	[Fact]
	public void Find_PlaceOnSurface_ShouldGiveItsSegment()
	{
		var surface = StreetSurfaces.Piece("rue x", -10, 20) with { Segment = "abc" };

		SegmentLocator.Find([surface], OnTheStreet, 5).Should().Be("abc");
	}

	/// <summary>
	/// Verifies that a surface without a segment gives none, even when the place lies on it.
	/// </summary>
	[Fact]
	public void Find_SurfaceWithoutSegment_ShouldGiveNone()
	{
		var surface = StreetSurfaces.Piece("rue x", -10, 20);

		SegmentLocator.Find([surface], OnTheStreet, 5).Should().BeNull();
	}

	/// <summary>
	/// Verifies that no surface at all gives none.
	/// </summary>
	[Fact]
	public void Find_NoSurface_ShouldGiveNone()
	{
		SegmentLocator.Find([], OnTheStreet, 5).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the accuracy of the place widens the reach: a surface 12 m away is out of reach with no accuracy, within reach with 5 m,
	/// and the widening stops at the cap.
	/// </summary>
	[Fact]
	public void Find_SurfaceBeyondTheSnapDistance_ShouldNeedTheAccuracyToReachIt()
	{
		var surface = StreetSurfaces.Piece("rue x", 12, 20) with { Segment = "abc" };
		var far = StreetSurfaces.Piece("rue x", 40, 20) with { Segment = "abc" };

		SegmentLocator.Find([surface], OnTheStreet, 0).Should().BeNull();
		SegmentLocator.Find([surface], OnTheStreet, 5).Should().Be("abc");
		SegmentLocator.Find([far], OnTheStreet, 500).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the nearest surface decides, also when a farther surface of another segment is within reach.
	/// </summary>
	[Fact]
	public void Find_TwoSurfacesInReach_ShouldGiveTheSegmentOfTheNearest()
	{
		var near = StreetSurfaces.Piece("rue x", -10, 20, id: "near") with { Segment = "near-key" };
		var farther = StreetSurfaces.Piece("rue y", 5, 20, sideMetres: 4, id: "far") with { Segment = "far-key" };

		SegmentLocator.Find([farther, near], OnTheStreet, 5).Should().Be("near-key");
	}

	/// <summary>
	/// Verifies that the nearest surface without a segment gives none, even when a farther surface has one.
	/// </summary>
	[Fact]
	public void Find_NearestSurfaceWithoutSegment_ShouldGiveNoneEvenWhenAFartherOneHasOne()
	{
		var near = StreetSurfaces.Piece("rue x", -10, 20, id: "near");
		var farther = StreetSurfaces.Piece("rue y", 5, 20, sideMetres: 4, id: "far") with { Segment = "far-key" };

		SegmentLocator.Find([farther, near], OnTheStreet, 5).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a place far from the only surface gives none.
	/// </summary>
	[Fact]
	public void Find_PlaceFarFromSurface_ShouldGiveNone()
	{
		var surface = StreetSurfaces.Piece("rue x", 500, 20) with { Segment = "abc" };

		SegmentLocator.Find([surface], OnTheStreet, 5).Should().BeNull();
	}
	#endregion
}
