using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Finds the street segment of a place from the zone surfaces the phone already holds, so that no position is ever sent to
///              learn it (ADR-0045 section 1). It takes the surface a spot check would take, and gives no segment when that surface has none.
/// </summary>
public static class SegmentLocator
{
	#region Public Methods
	/// <summary>
	/// Finds the key of the segment of the street surface nearest to a place.
	/// </summary>
	/// <param name="surfaces">The zone surfaces around the place, as the server gave them.</param>
	/// <param name="place">The place.</param>
	/// <param name="accuracyMetres">The accuracy of the place in metres, which widens the distance the place may be from the surface.</param>
	/// <returns>The segment key, or <see langword="null"/> when no surface is near enough or the nearest surface has no segment.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="surfaces"/> is <see langword="null"/>.</exception>
	public static string? Find(IReadOnlyList<ZoneSurface> surfaces, GeoPoint place, double accuracyMetres)
	{
		ArgumentNullException.ThrowIfNull(surfaces);
		ZoneSurface? nearest = null;
		var nearestMetres = double.PositiveInfinity;
		foreach (var surface in surfaces)
		{
			var metres = surface.Shape.ClosestTo(place).Metres;
			if (metres < nearestMetres)
			{
				nearestMetres = metres;
				nearest = surface;
			}
		}

		var reach = SpotDecider.ZoneSnapMetres + Math.Min(Math.Max(accuracyMetres, 0), SpotDecider.ZoneSnapAccuracyCapMetres);
		return nearest is not null && nearestMetres <= reach && !string.IsNullOrEmpty(nearest.Segment) ? nearest.Segment : null;
	}
	#endregion
}
