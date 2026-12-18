using NetTopologySuite.Geometries;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.SectorMailles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>sector_mailles</c>: a maille of a resident sector. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class SectorMailleRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the surface of the maille, in EPSG:3857.
	/// </summary>
	public MultiPolygon Shape { get; set; } = default!;

	/// <summary>
	/// Gets or sets the zone code of the maille.
	/// </summary>
	public string ZoneCode { get; set; } = default!;

	/// <summary>
	/// Gets or sets the French name of the maille.
	/// </summary>
	public string? NameFrench { get; set; }
	#endregion
}
