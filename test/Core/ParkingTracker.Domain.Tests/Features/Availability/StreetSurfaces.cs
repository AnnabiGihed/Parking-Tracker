using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the street surfaces of the segment tests: thin rectangles laid in a row along an east-west street in Ixelles, in
///              Web Mercator, with lengths, offsets and shifts given in metres on the ground, so that a test reads in the unit the
///              rules use.
/// </summary>
public static class StreetSurfaces
{
	#region Constants
	/// <summary>
	/// The width of a surface in metres.
	/// </summary>
	public const double WidthMetres = 6;
	#endregion

	#region Static Instances
	/// <summary>
	/// The start of the street in Web Mercator.
	/// </summary>
	private static readonly MercatorPoint Origin = WebMercator.ToMercator(ZoneBuilder.Here);

	/// <summary>
	/// How many Mercator units one metre on the ground is at the latitude of the street.
	/// </summary>
	private static readonly double UnitsPerMetre = 1 / Math.Cos(ZoneBuilder.Here.Latitude * Math.PI / 180);
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates one surface along the street.
	/// </summary>
	/// <param name="street">The street name, in French and Dutch.</param>
	/// <param name="startMetres">The distance of the start of the surface from the start of the street.</param>
	/// <param name="lengthMetres">The length of the surface.</param>
	/// <param name="sideMetres">The distance of the middle of the surface from the axis of the street, positive to the north.</param>
	/// <param name="id">The identifier of the surface.</param>
	/// <returns>The surface.</returns>
	public static ZoneSurface Piece(string street, double startMetres, double lengthMetres, double sideMetres = 0, string? id = null)
	{
		var west = Origin.X + (startMetres * UnitsPerMetre);
		var east = west + (lengthMetres * UnitsPerMetre);
		var south = Origin.Y + ((sideMetres - (WidthMetres / 2)) * UnitsPerMetre);
		var north = south + (WidthMetres * UnitsPerMetre);
		MercatorPoint[] ring = [new(west, south), new(east, south), new(east, north), new(west, north), new(west, south)];
		return new ZoneSurface(id ?? $"{street}-{startMetres}-{sideMetres}", street, street, "IXELLES", 1, "IXE1", new SurfaceShape([[ring]]));
	}

	/// <summary>
	/// Creates the surfaces of a street of equal pieces laid end to end.
	/// </summary>
	/// <param name="street">The street name.</param>
	/// <param name="pieceMetres">The length of each piece.</param>
	/// <param name="count">The number of pieces.</param>
	/// <param name="bothSides">Whether each piece has a twin on the other side of the street.</param>
	/// <returns>The surfaces, nearest the start of the street first.</returns>
	public static IReadOnlyList<ZoneSurface> Street(string street, double pieceMetres, int count, bool bothSides = false)
	{
		var surfaces = new List<ZoneSurface>();
		for (var index = 0; index < count; index++)
		{
			surfaces.Add(Piece(street, index * pieceMetres, pieceMetres, bothSides ? WidthMetres : 0));
			if (bothSides)
			{
				surfaces.Add(Piece(street, index * pieceMetres, pieceMetres, -WidthMetres));
			}
		}

		return surfaces;
	}

	/// <summary>
	/// Moves surfaces on the ground.
	/// </summary>
	/// <param name="surfaces">The surfaces.</param>
	/// <param name="eastMetres">The distance to the east.</param>
	/// <param name="northMetres">The distance to the north.</param>
	/// <returns>The surfaces moved, without identifiers, as a snapshot published again gives them; the bounds are computed again, which a copy of the record would not do.</returns>
	public static IReadOnlyList<ZoneSurface> Shift(IEnumerable<ZoneSurface> surfaces, double eastMetres, double northMetres = 0)
	{
		return [.. surfaces.Select(surface => Moved(surface, eastMetres * UnitsPerMetre, northMetres * UnitsPerMetre))];
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a copy of a surface moved by Mercator units.
	/// </summary>
	/// <param name="surface">The surface.</param>
	/// <param name="eastUnits">The distance to the east.</param>
	/// <param name="northUnits">The distance to the north.</param>
	/// <returns>The moved surface.</returns>
	private static ZoneSurface Moved(ZoneSurface surface, double eastUnits, double northUnits)
	{
		var polygons = surface.Shape.Polygons
			.Select(rings => (IReadOnlyList<IReadOnlyList<MercatorPoint>>)[.. rings.Select(ring => (IReadOnlyList<MercatorPoint>)[.. ring.Select(point => new MercatorPoint(point.X + eastUnits, point.Y + northUnits))])])
			.ToList();
		return new ZoneSurface(null, surface.FrenchName, surface.DutchName, surface.Municipality, surface.ColourCode, surface.ZoneCode, new SurfaceShape(polygons));
	}
	#endregion
}
