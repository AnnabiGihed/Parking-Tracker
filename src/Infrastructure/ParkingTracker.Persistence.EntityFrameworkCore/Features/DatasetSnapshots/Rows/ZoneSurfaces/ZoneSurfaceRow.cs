using NetTopologySuite.Geometries;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ZoneSurfaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>zone_surfaces</c>: a street surface of a municipality (zone surface). It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class ZoneSurfaceRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the surface of the zone, in EPSG:3857 as upstream sent it.
	/// </summary>
	public MultiPolygon Shape { get; set; } = default!;

	/// <summary>
	/// Gets or sets the identifier upstream gave the zone, when it gave one.
	/// </summary>
	public string? ZoneId { get; set; }

	/// <summary>
	/// Gets or sets the French name of the zone.
	/// </summary>
	public string FrenchName { get; set; } = default!;

	/// <summary>
	/// Gets or sets the Dutch name of the zone.
	/// </summary>
	public string DutchName { get; set; } = default!;

	/// <summary>
	/// Gets or sets the municipality of the zone.
	/// </summary>
	public string Municipality { get; set; } = default!;

	/// <summary>
	/// Gets or sets the colour code of the zone, when upstream gave one.
	/// </summary>
	public int? ColourCode { get; set; }

	/// <summary>
	/// Gets or sets the zone code, when upstream gave one.
	/// </summary>
	public string? ZoneCode { get; set; }
	#endregion
}
