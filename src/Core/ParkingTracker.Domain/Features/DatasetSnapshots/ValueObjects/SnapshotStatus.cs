namespace ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Where a dataset snapshot is in its life: staged, validated, then published or rejected, and superseded by a newer
///              published one. The numbers are stable.
/// </summary>
public enum SnapshotStatus
{
	/// <summary>
	/// The rows are copied and not checked yet.
	/// </summary>
	Staged = 1,

	/// <summary>
	/// The parsers and shape checks passed; the coverage area has not decided yet.
	/// </summary>
	Validated = 2,

	/// <summary>
	/// The coverage area serves the snapshot.
	/// </summary>
	Published = 3,

	/// <summary>
	/// Invalid rows or the publication guard refused the snapshot; an admin may still approve it.
	/// </summary>
	Rejected = 4,

	/// <summary>
	/// A newer snapshot of the same area and source was published; cleaned up after seven days.
	/// </summary>
	Superseded = 5,
}
