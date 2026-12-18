using NetTopologySuite.Geometries;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ReservedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>reserved_spaces</c>: an on-street space with its reservation type. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class ReservedSpaceRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the position of the space, in EPSG:3857.
	/// </summary>
	public Point Position { get; set; } = default!;

	/// <summary>
	/// Gets or sets the reservation type code; zero means not reserved.
	/// </summary>
	public int ReservationType { get; set; }
	#endregion
}
