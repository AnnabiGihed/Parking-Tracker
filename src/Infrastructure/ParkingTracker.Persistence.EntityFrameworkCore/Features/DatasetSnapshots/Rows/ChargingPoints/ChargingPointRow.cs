using NetTopologySuite.Geometries;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ChargingPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>charging_points</c>: a charging station. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class ChargingPointRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the position of the station, in EPSG:3857.
	/// </summary>
	public Point Position { get; set; } = default!;

	/// <summary>
	/// Gets or sets the operator of the station.
	/// </summary>
	public string? Operator { get; set; }

	/// <summary>
	/// Gets or sets the number of charging points as upstream wrote it.
	/// </summary>
	public string? Points { get; set; }

	/// <summary>
	/// Gets or sets the power as upstream wrote it.
	/// </summary>
	public string? Power { get; set; }

	/// <summary>
	/// Gets or sets the connector standard.
	/// </summary>
	public string? Standard { get; set; }

	/// <summary>
	/// Gets or sets the type of current.
	/// </summary>
	public string? Type { get; set; }
	#endregion
}
