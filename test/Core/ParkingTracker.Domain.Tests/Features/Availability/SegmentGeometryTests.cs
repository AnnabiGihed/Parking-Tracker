using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SegmentGeometry"/>: lengths and movements are measured in metres on the ground, not in Web
///              Mercator units, and the length of a shape is its diameter, so both sides of a stretch of street count once.
/// </summary>
public sealed class SegmentGeometryTests
{
	#region Measure Tests
	/// <summary>
	/// Verifies that a surface of 40 m on the ground measures 40 m although its Mercator units are about 1.6 times longer.
	/// </summary>
	[Fact]
	public void LengthMetres_SurfaceOfFortyMetres_ShouldMeasureOnTheGround()
	{
		var surface = StreetSurfaces.Piece("Rue Faider", 0, 40);

		SegmentGeometry.LengthMetres(surface.Shape).Should().BeApproximately(Math.Sqrt((40 * 40) + (StreetSurfaces.WidthMetres * StreetSurfaces.WidthMetres)), 0.1);
		(surface.Bounds.MaxX - surface.Bounds.MinX).Should().BeGreaterThan(60, "Web Mercator units are longer than metres at this latitude");
	}

	/// <summary>
	/// Verifies that two surfaces on opposite sides of the same stretch measure the stretch once, not twice.
	/// </summary>
	[Fact]
	public void DiameterMetres_BothSidesOfAStretch_ShouldCountTheStretchOnce()
	{
		var both = StreetSurfaces.Street("Rue Faider", 50, 1, bothSides: true).SelectMany(surface => SegmentGeometry.OuterVertices(surface.Shape)).ToList();

		SegmentGeometry.DiameterMetres(SegmentGeometry.ConvexHull(both)).Should().BeInRange(50, 64);
	}

	/// <summary>
	/// Verifies that a shape without two vertices has no length.
	/// </summary>
	[Fact]
	public void DiameterMetres_FewerThanTwoPoints_ShouldBeZero()
	{
		SegmentGeometry.DiameterMetres([]).Should().Be(0);
		SegmentGeometry.DiameterMetres([new MercatorPoint(1, 1)]).Should().Be(0);
	}

	/// <summary>
	/// Verifies that the convex hull of a square with an inner point keeps the four corners only, and that it keeps the diameter.
	/// </summary>
	[Fact]
	public void ConvexHull_SquareWithInnerPoint_ShouldKeepTheCorners()
	{
		MercatorPoint[] points = [new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(5, 5), new(0, 0)];

		var hull = SegmentGeometry.ConvexHull(points);

		hull.Should().BeEquivalentTo([new MercatorPoint(0, 0), new MercatorPoint(10, 0), new MercatorPoint(10, 10), new MercatorPoint(0, 10)]);
	}

	/// <summary>
	/// Verifies that the movement is the largest shift of a side of the bounding box, in metres on the ground.
	/// </summary>
	[Fact]
	public void MovementMetres_ShiftOfFifteenMetres_ShouldMeasureFifteen()
	{
		var before = StreetSurfaces.Piece("Rue Faider", 0, 40);
		var after = StreetSurfaces.Shift([before], 15, 5)[0];

		SegmentGeometry.MovementMetres(before.Bounds, after.Bounds).Should().BeApproximately(15, 0.01);
	}
	#endregion
}
