using NetTopologySuite.Geometries;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.CarParks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>car_parks</c>: a car park. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class CarParkRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the position of the car park, in EPSG:3857.
	/// </summary>
	public Point Position { get; set; } = default!;

	/// <summary>
	/// Gets or sets the name of the car park.
	/// </summary>
	public string? Name { get; set; }

	/// <summary>
	/// Gets or sets the address of the car park.
	/// </summary>
	public string Address { get; set; } = default!;

	/// <summary>
	/// Gets or sets the capacity as upstream wrote it.
	/// </summary>
	public string? Capacity { get; set; }

	/// <summary>
	/// Gets or sets the capacity for disabled drivers as upstream wrote it.
	/// </summary>
	public string? DisabledCapacity { get; set; }

	/// <summary>
	/// Gets or sets the operator of the car park.
	/// </summary>
	public string? Operator { get; set; }

	/// <summary>
	/// Gets or sets the phone number of the operator.
	/// </summary>
	public string? Phone { get; set; }

	/// <summary>
	/// Gets or sets the maximum vehicle height as upstream wrote it.
	/// </summary>
	public string? MaxHeight { get; set; }
	#endregion
}
