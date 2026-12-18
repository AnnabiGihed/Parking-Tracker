using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleMakes;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>reference_vehicle_makes</c>: a curated vehicle make with the spellings the catalogue sources use for it. It
///              is a plain row, written by bulk copy and read through no-tracking queries, with no behaviour; its key is the snapshot
///              and the position of the row in it, which is the order the screens show the makes in.
/// </summary>
public sealed class VehicleMakeRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the stable code of the make, for example <c>mercedes-benz</c>; never renamed once released.
	/// </summary>
	public string MakeCode { get; set; } = default!;

	/// <summary>
	/// Gets or sets the display name, the same in every language.
	/// </summary>
	public string Name { get; set; } = default!;

	/// <summary>
	/// Gets or sets the other spellings of the make as a JSON array of texts.
	/// </summary>
	public string Aliases { get; set; } = default!;
	#endregion
}
