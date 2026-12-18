using NetTopologySuite.Geometries;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AddressPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>address_points</c>: an address point. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class AddressPointRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the position of the address, in EPSG:3857.
	/// </summary>
	public Point Position { get; set; } = default!;

	/// <summary>
	/// Gets or sets the house number as upstream wrote it.
	/// </summary>
	public string Text { get; set; } = default!;

	/// <summary>
	/// Gets or sets the numeric part of the house number.
	/// </summary>
	public int HouseNumber { get; set; }

	/// <summary>
	/// Gets or sets the letter of the house number in lower case, empty when there is none.
	/// </summary>
	public string HouseLetter { get; set; } = default!;
	#endregion
}
