using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;

namespace ParkingTracker.Domain.Features.Availability.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One street segment of spot availability (ADR-0045 section 1): a block of about 100 to 200 m of the surfaces of one
///              street in one municipality, under a stable key that the phone sends and the server counts by. The shape is the
///              union of the polygons of its surfaces in Web Mercator (EPSG:3857), not merged, so a position that lies on a surface
///              of the block lies on the segment.
/// </summary>
/// <param name="Key">The stable key, a short hexadecimal hash of the municipality, the street and the block ordinal.</param>
/// <param name="AreaCode">The code of the municipality area the street was published for.</param>
/// <param name="FrenchStreet">The street name in French; empty when upstream gave none.</param>
/// <param name="DutchStreet">The street name in Dutch; empty when upstream gave none.</param>
/// <param name="Shape">The polygons of the surfaces of the block, in Web Mercator.</param>
/// <param name="Retired"><see langword="true"/> for a stored segment whose key the last rebuild no longer produced; it is kept only so an older app still resolves it.</param>
public sealed record AvailabilitySegment(string Key, string AreaCode, string FrenchStreet, string DutchStreet, SurfaceShape Shape, bool Retired = false)
{
	#region Properties
	/// <summary>
	/// Gets the bounding box of the outer rings of <see cref="Shape"/>, computed once.
	/// </summary>
	public MercatorBounds Bounds { get; } = Shape.Bounds;
	#endregion
}
