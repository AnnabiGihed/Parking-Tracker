using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What every snapshot row table shares: the snapshot the row belongs to and the position of the row in it, which
///              together are the key. Rows are immutable facts, not aggregate state (ADR-0010): a bulk copy writes them once, and
///              only the snapshot's cleanup removes them.
/// </summary>
public abstract class SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the snapshot the row belongs to.
	/// </summary>
	public DatasetSnapshotId SnapshotId { get; set; } = default!;

	/// <summary>
	/// Gets or sets the position of the row in its snapshot, counted from zero in the order upstream sent the rows.
	/// </summary>
	public int Ordinal { get; set; }
	#endregion
}
