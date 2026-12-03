using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that deletes the snapshots and runs that are past their retention (architecture 5.6). The rows of a snapshot and
///              the steps of a run go with it. The snapshot a published dataset serves is never deleted.
/// </summary>
public interface IExpiredDataCleaner
{
	#region Methods
	/// <summary>
	/// Deletes what is older than the cutoffs, in one transaction.
	/// </summary>
	/// <param name="cutoffs">The moments each kind of data is kept until.</param>
	/// <param name="cancellationToken">Cancels the deletion.</param>
	/// <returns>A task with the number of rows deleted of each kind.</returns>
	Task<CleanupCounts> DeleteExpiredAsync(CleanupCutoffs cutoffs, CancellationToken cancellationToken);
	#endregion
}
