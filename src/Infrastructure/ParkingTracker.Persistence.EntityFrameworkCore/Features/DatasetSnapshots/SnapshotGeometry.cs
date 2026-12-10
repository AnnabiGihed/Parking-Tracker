using NetTopologySuite.Geometries;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Converts between the geometry of the domain value objects and the NetTopologySuite geometry of the row tables
///              (ADR-0010: NetTopologySuite types stay in this project). Every geometry is in EPSG:3857, as upstream sent it. Shapes
///              and address points already hold Mercator coordinates and cross unchanged; points that the domain holds as latitude
///              and longitude are converted with <see cref="WebMercator"/>, which is the same formula the upstream parsers used in
///              the other direction, so the values come back to within floating-point rounding.
/// </summary>
internal static class SnapshotGeometry
{
	#region Constants
	/// <summary>
	/// The spatial reference system of every geometry column.
	/// </summary>
	public const int WebMercatorSrid = 3857;
	#endregion

	#region Static Instances
	/// <summary>
	/// Makes the geometries of the row tables.
	/// </summary>
	private static readonly GeometryFactory Factory = new(new PrecisionModel(), WebMercatorSrid);
	#endregion

	#region Public Methods
	/// <summary>
	/// Makes the point of a position given as latitude and longitude.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <returns>The point in EPSG:3857.</returns>
	public static Point ToPoint(GeoPoint position) => ToPoint(WebMercator.ToMercator(position));

	/// <summary>
	/// Makes the point of a position that is already in EPSG:3857.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <returns>The point in EPSG:3857.</returns>
	public static Point ToPoint(MercatorPoint position) => Factory.CreatePoint(new Coordinate(position.X, position.Y));

	/// <summary>
	/// Makes the multi-polygon of a surface. A polygon without rings is skipped and an open ring is closed, because upstream sends
	/// closed rings and PostGIS refuses an open one.
	/// </summary>
	/// <param name="shape">The surface.</param>
	/// <returns>The multi-polygon in EPSG:3857, empty when the surface has no polygon.</returns>
	/// <exception cref="ArgumentException">A ring has fewer than three distinct vertices.</exception>
	public static MultiPolygon ToMultiPolygon(SurfaceShape shape)
	{
		ArgumentNullException.ThrowIfNull(shape);
		var polygons = shape.Polygons
			.Where(rings => rings.Count > 0)
			.Select(rings => Factory.CreatePolygon(ToRing(rings[0]), [.. rings.Skip(1).Select(ToRing)]))
			.ToArray();
		return Factory.CreateMultiPolygon(polygons);
	}

	/// <summary>
	/// Makes the geometry of a roadwork or event: a multi-point for its points, a multi-polygon for its surface, and an empty
	/// multi-point when it has neither.
	/// </summary>
	/// <param name="item">The roadwork or event.</param>
	/// <returns>The geometry in EPSG:3857.</returns>
	public static Geometry ToGeometry(WorkItem item)
	{
		ArgumentNullException.ThrowIfNull(item);
		if (item.Points is not null)
		{
			return Factory.CreateMultiPoint([.. item.Points.Select(ToPoint)]);
		}

		return item.Surface is not null ? ToMultiPolygon(item.Surface) : Factory.CreateMultiPoint();
	}

	/// <summary>
	/// Makes the rectangle of a bounding box given as latitude and longitude, in EPSG:3857.
	/// </summary>
	/// <param name="box">The bounding box.</param>
	/// <returns>The rectangle as a polygon.</returns>
	public static Geometry ToRectangle(GeoBox box)
	{
		var southWest = WebMercator.ToMercator(new GeoPoint(box.South, box.West));
		var northEast = WebMercator.ToMercator(new GeoPoint(box.North, box.East));
		return Factory.ToGeometry(new Envelope(southWest.X, northEast.X, southWest.Y, northEast.Y));
	}

	/// <summary>
	/// Makes the rectangle of a bounding box given as latitude and longitude, in EPSG:3857, grown on every side by a distance on
	/// the ground. The Web Mercator unit is longer than a metre away from the equator, so the growth is scaled by the latitude of
	/// the middle of the box.
	/// </summary>
	/// <param name="box">The bounding box.</param>
	/// <param name="metres">How far to grow the rectangle on every side, in metres on the ground.</param>
	/// <returns>The grown rectangle as a polygon.</returns>
	public static Geometry ToRectangle(GeoBox box, double metres)
	{
		var southWest = WebMercator.ToMercator(new GeoPoint(box.South, box.West));
		var northEast = WebMercator.ToMercator(new GeoPoint(box.North, box.East));
		var growth = metres / Math.Cos(((box.South + box.North) / 2) * Math.PI / 180);
		var envelope = new Envelope(southWest.X, northEast.X, southWest.Y, northEast.Y);
		envelope.ExpandBy(growth);
		return Factory.ToGeometry(envelope);
	}

	/// <summary>
	/// Reads the surface of a multi-polygon.
	/// </summary>
	/// <param name="geometry">The multi-polygon.</param>
	/// <returns>The surface with the same polygons, rings and vertices.</returns>
	public static SurfaceShape ToShape(MultiPolygon geometry)
	{
		ArgumentNullException.ThrowIfNull(geometry);
		var polygons = geometry.Geometries.Cast<Polygon>()
			.Select(polygon => (IReadOnlyList<IReadOnlyList<MercatorPoint>>)[ToVertices(polygon.ExteriorRing), .. polygon.InteriorRings.Select(ToVertices)])
			.ToList();
		return new SurfaceShape(polygons);
	}

	/// <summary>
	/// Reads the position of a point as latitude and longitude.
	/// </summary>
	/// <param name="point">The point in EPSG:3857.</param>
	/// <returns>The position.</returns>
	public static GeoPoint ToGeoPoint(Point point)
	{
		ArgumentNullException.ThrowIfNull(point);
		return WebMercator.ToGeo(new MercatorPoint(point.X, point.Y));
	}

	/// <summary>
	/// Reads the position of a point as Mercator coordinates.
	/// </summary>
	/// <param name="point">The point in EPSG:3857.</param>
	/// <returns>The position.</returns>
	public static MercatorPoint ToMercatorPoint(Point point)
	{
		ArgumentNullException.ThrowIfNull(point);
		return new MercatorPoint(point.X, point.Y);
	}

	/// <summary>
	/// Reads the points or the surface of a roadwork or event.
	/// </summary>
	/// <param name="geometry">The stored geometry.</param>
	/// <returns>The points of a multi-point, the surface of a multi-polygon, and neither for an empty geometry.</returns>
	public static (IReadOnlyList<GeoPoint>? Points, SurfaceShape? Surface) ToWorkShape(Geometry geometry)
	{
		ArgumentNullException.ThrowIfNull(geometry);
		return geometry switch
		{
			MultiPolygon polygons when !polygons.IsEmpty => (null, ToShape(polygons)),
			MultiPoint points when !points.IsEmpty => ([.. points.Geometries.Cast<Point>().Select(ToGeoPoint)], null),
			_ => (null, null),
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a closed ring from vertices.
	/// </summary>
	/// <param name="vertices">The vertices, closed or not.</param>
	/// <returns>The ring.</returns>
	private static LinearRing ToRing(IReadOnlyList<MercatorPoint> vertices)
	{
		var coordinates = vertices.Select(vertex => new Coordinate(vertex.X, vertex.Y)).ToList();
		if (coordinates.Count > 0 && !coordinates[0].Equals2D(coordinates[^1]))
		{
			coordinates.Add(coordinates[0].Copy());
		}

		return Factory.CreateLinearRing([.. coordinates]);
	}

	/// <summary>
	/// Reads the vertices of a ring.
	/// </summary>
	/// <param name="ring">The ring.</param>
	/// <returns>The vertices, closed as stored.</returns>
	private static IReadOnlyList<MercatorPoint> ToVertices(LineString ring)
	{
		return [.. ring.Coordinates.Select(coordinate => new MercatorPoint(coordinate.X, coordinate.Y))];
	}
	#endregion
}
