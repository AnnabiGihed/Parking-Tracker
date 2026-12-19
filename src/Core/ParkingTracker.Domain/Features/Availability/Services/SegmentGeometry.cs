using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;

namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Measures shapes in metres on the ground for <see cref="SegmentBuilder"/>, correcting Web Mercator units for the latitude of
///              Brussels. The length of a shape is its diameter, so the surfaces on both sides of a stretch count that stretch once. It
///              is managed code because the domain is shared with the phone and holds no NetTopologySuite type (ADR-0010).
/// </summary>
public static class SegmentGeometry
{
	#region Public Methods
	/// <summary>
	/// Gets how many metres on the ground one Mercator unit is at the middle of a box.
	/// </summary>
	/// <param name="bounds">The bounding box.</param>
	/// <returns>The cosine of the latitude of the middle of the box.</returns>
	public static double GroundMetresPerUnit(MercatorBounds bounds)
	{
		var middle = new MercatorPoint(0, (bounds.MinY + bounds.MaxY) / 2);
		return Math.Cos(WebMercator.ToGeo(middle).Latitude * Math.PI / 180);
	}

	/// <summary>
	/// Gets the vertices of the outer rings of a shape.
	/// </summary>
	/// <param name="shape">The shape.</param>
	/// <returns>The vertices, closing vertices included.</returns>
	public static IReadOnlyList<MercatorPoint> OuterVertices(SurfaceShape shape)
	{
		ArgumentNullException.ThrowIfNull(shape);
		return [.. shape.Polygons.Where(rings => rings.Count > 0).SelectMany(rings => rings[0])];
	}

	/// <summary>
	/// Makes the convex hull of points, which has the same diameter as the points and far fewer of them (Andrew's monotone chain).
	/// </summary>
	/// <param name="points">The points.</param>
	/// <returns>The vertices of the hull, in a fixed order; the points themselves when there are fewer than three.</returns>
	public static IReadOnlyList<MercatorPoint> ConvexHull(IEnumerable<MercatorPoint> points)
	{
		ArgumentNullException.ThrowIfNull(points);
		var sorted = points.Distinct().OrderBy(point => point.X).ThenBy(point => point.Y).ToList();
		if (sorted.Count < 3)
		{
			return sorted;
		}

		var lower = HalfHull(sorted);
		sorted.Reverse();
		var upper = HalfHull(sorted);
		return [.. lower.Take(lower.Count - 1), .. upper.Take(upper.Count - 1)];
	}

	/// <summary>
	/// Measures the length of a set of points as the longest straight distance between two of them.
	/// </summary>
	/// <param name="points">The points, in Web Mercator; the hull of a large set is much faster.</param>
	/// <returns>The length in metres; 0 for fewer than two points.</returns>
	public static double DiameterMetres(IReadOnlyList<MercatorPoint> points)
	{
		ArgumentNullException.ThrowIfNull(points);
		if (points.Count < 2)
		{
			return 0;
		}

		double longest = 0;
		for (var first = 0; first < points.Count; first++)
		{
			for (var second = first + 1; second < points.Count; second++)
			{
				longest = Math.Max(longest, GeoMath.Distance(points[first], points[second]));
			}
		}

		var bounds = new MercatorBounds(0, points.Min(point => point.Y), 0, points.Max(point => point.Y));
		return longest * GroundMetresPerUnit(bounds);
	}

	/// <summary>
	/// Measures the length of a surface as its diameter, which is the length along the kerb of a street surface whatever its direction.
	/// </summary>
	/// <param name="shape">The shape.</param>
	/// <returns>The length in metres; 0 for a shape without a vertex.</returns>
	public static double LengthMetres(SurfaceShape shape)
	{
		return DiameterMetres(ConvexHull(OuterVertices(shape)));
	}

	/// <summary>
	/// Measures how far a shape moved, as the largest shift of one of the four sides of its bounding box.
	/// </summary>
	/// <param name="before">The bounding box before.</param>
	/// <param name="after">The bounding box after.</param>
	/// <returns>The movement in metres.</returns>
	public static double MovementMetres(MercatorBounds before, MercatorBounds after)
	{
		var units = new[]
		{
			Math.Abs(after.MinX - before.MinX),
			Math.Abs(after.MinY - before.MinY),
			Math.Abs(after.MaxX - before.MaxX),
			Math.Abs(after.MaxY - before.MaxY),
		};
		return units.Max() * GroundMetresPerUnit(before);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds one chain of the hull from points sorted in one direction, keeping only left turns.
	/// </summary>
	/// <param name="sorted">The points, sorted.</param>
	/// <returns>The chain, from the first to the last point.</returns>
	private static List<MercatorPoint> HalfHull(List<MercatorPoint> sorted)
	{
		var chain = new List<MercatorPoint>();
		foreach (var point in sorted)
		{
			while (chain.Count >= 2 && Cross(chain[^2], chain[^1], point) <= 0)
			{
				chain.RemoveAt(chain.Count - 1);
			}

			chain.Add(point);
		}

		return chain;
	}

	/// <summary>
	/// Gets the cross product of the vectors from an origin to two points: positive for a left turn.
	/// </summary>
	/// <param name="origin">The origin.</param>
	/// <param name="first">The first point.</param>
	/// <param name="second">The second point.</param>
	/// <returns>The cross product.</returns>
	private static double Cross(MercatorPoint origin, MercatorPoint first, MercatorPoint second)
	{
		return ((first.X - origin.X) * (second.Y - origin.Y)) - ((first.Y - origin.Y) * (second.X - origin.X));
	}
	#endregion
}
