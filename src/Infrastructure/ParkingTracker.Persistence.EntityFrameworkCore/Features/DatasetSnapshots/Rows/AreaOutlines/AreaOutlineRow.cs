using NetTopologySuite.Geometries;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AreaOutlines;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>area_outlines</c>: the outline of a municipality. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class AreaOutlineRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the code of the municipality, the slug of the reference data.
	/// </summary>
	public string AreaCode { get; set; } = default!;

	/// <summary>
	/// Gets or sets the national (NIS) code of the municipality.
	/// </summary>
	public string NationalCode { get; set; } = default!;

	/// <summary>
	/// Gets or sets the French name of the municipality.
	/// </summary>
	public string FrenchName { get; set; } = default!;

	/// <summary>
	/// Gets or sets the Dutch name of the municipality.
	/// </summary>
	public string DutchName { get; set; } = default!;

	/// <summary>
	/// Gets or sets the outline of the municipality, in EPSG:3857 as upstream sent it.
	/// </summary>
	public MultiPolygon Shape { get; set; } = default!;
	#endregion
}
