using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ZoneSurfaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Gives each published zone surface the key of its street segment (ADR-0045 section 1), so that <c>GET /zones</c> carries it
///              and the phone finds the segment of its position without sending the position. A surface with no segment, because none is
///              built yet or the street has no name, gets no key. Retired segments are never given.
/// </summary>
internal sealed class ZoneSegmentResolver
{
	#region Fields
	/// <summary>
	/// The server database context; its queries are never tracked.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ZoneSegmentResolver"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public ZoneSegmentResolver(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Turns stored zone rows into surfaces that carry their segment key.
	/// </summary>
	/// <param name="rows">The stored rows.</param>
	/// <param name="sources">The published snapshots the rows came from, which tell the area of each row.</param>
	/// <param name="box">The box the rows were read for, or <see langword="null"/> for every row.</param>
	/// <param name="cancellationToken">Cancels the read of the segments.</param>
	/// <returns>A task with the surfaces, in the order of the rows.</returns>
	public async Task<IReadOnlyList<ZoneSurface>> ResolveAsync(IReadOnlyList<ZoneSurfaceRow> rows, IReadOnlyList<PublishedSource> sources, GeoBox? box, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(sources);
		if (rows.Count == 0)
		{
			return [];
		}

		var areaBySnapshot = sources.ToDictionary(source => source.SnapshotId, source => source.Area.Value);
		var areas = areaBySnapshot.Values.Distinct(StringComparer.Ordinal).ToList();
		var segments = dbContext.Set<AvailabilitySegmentRow>().AsNoTracking().Where(segment => segment.RetiredOn == null && areas.Contains(segment.AreaCode));
		if (box is { } bounds)
		{
			var rectangle = SnapshotGeometry.ToRectangle(bounds);
			segments = segments.Where(segment => segment.Shape.Intersects(rectangle));
		}

		var found = await segments.OrderBy(segment => segment.Key).ToListAsync(cancellationToken).ConfigureAwait(false);
		var byStreet = found.ToLookup(segment => (segment.AreaCode, Street: SegmentKey.StreetOf(segment.FrenchStreet, segment.DutchStreet)));
		return [.. rows.Select(row => ToSurface(row, FindKey(row, areaBySnapshot, byStreet)))];
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds the key of the segment that holds a point inside a surface; when several segments of the street do (they overlap at a seam),
	/// the one that shares the most area with the surface wins, then the lowest key.
	/// </summary>
	/// <param name="row">The stored surface.</param>
	/// <param name="areaBySnapshot">The area of each published snapshot.</param>
	/// <param name="byStreet">The active segments by area and street.</param>
	/// <returns>The key, or <see langword="null"/> when no segment holds the surface.</returns>
	private static string? FindKey(ZoneSurfaceRow row, Dictionary<DatasetSnapshotId, string> areaBySnapshot, ILookup<(string AreaCode, string Street), AvailabilitySegmentRow> byStreet)
	{
		if (!areaBySnapshot.TryGetValue(row.SnapshotId, out var area) || row.Shape.IsEmpty)
		{
			return null;
		}

		Point inside = row.Shape.InteriorPoint;
		var holding = byStreet[(area, SegmentKey.StreetOf(row.FrenchName, row.DutchName))].Where(segment => Holds(segment, inside)).ToList();
		return holding.Count <= 1
			? holding.FirstOrDefault()?.Key
			: holding.OrderByDescending(segment => OverlapArea(segment, row)).ThenBy(segment => segment.Key, StringComparer.Ordinal).First().Key;
	}

	/// <summary>
	/// Tells whether a point lies in a segment, one polygon at a time: the polygons of a segment abut each other, so the whole
	/// multi-polygon is not a valid geometry and a topology test against it can throw.
	/// </summary>
	/// <param name="segment">The segment.</param>
	/// <param name="point">The point.</param>
	/// <returns><see langword="true"/> when a polygon of the segment holds the point.</returns>
	private static bool Holds(AvailabilitySegmentRow segment, Point point)
	{
		return segment.Shape.Geometries.Any(part => part.Intersects(point));
	}

	/// <summary>
	/// Measures how much of a surface lies in a segment.
	/// </summary>
	/// <param name="segment">The segment.</param>
	/// <param name="row">The stored surface.</param>
	/// <returns>The shared area, summed over the polygons of the segment, or 0 when the overlay of the two shapes is not possible.</returns>
	private static double OverlapArea(AvailabilitySegmentRow segment, ZoneSurfaceRow row)
	{
		try
		{
			return segment.Shape.Geometries.Sum(part => part.Intersection(row.Shape).Area);
		}
		catch (TopologyException)
		{
			// A malformed shape must not fail the whole answer; it only loses the tie-break.
			return 0;
		}
	}

	/// <summary>
	/// Makes the surface of a stored row.
	/// </summary>
	/// <param name="row">The stored surface.</param>
	/// <param name="segment">The key of its segment, or <see langword="null"/>.</param>
	/// <returns>The surface.</returns>
	private static ZoneSurface ToSurface(ZoneSurfaceRow row, string? segment)
	{
		return new ZoneSurface(row.ZoneId, row.FrenchName, row.DutchName, row.Municipality, row.ColourCode, row.ZoneCode, SnapshotGeometry.ToShape(row.Shape), segment);
	}
	#endregion
}
