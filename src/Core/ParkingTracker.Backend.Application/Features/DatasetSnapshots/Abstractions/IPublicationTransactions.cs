using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that opens the transaction of one publication (architecture 5.6). The transaction defers the row foreign keys
///              so that the snapshot can be saved after its rows, locks the area so that two jobs of one area publish one after the
///              other, and sets a savepoint before the rows so that a download that fails or finds nothing new leaves no rows behind.
///              Everything the handler does while it is open, the row copy and the save of the aggregates, commits or rolls back as one.
/// </summary>
public interface IPublicationTransactions
{
	#region Methods
	/// <summary>
	/// Begins the transaction, sets a lock timeout of 120 seconds, defers the row foreign keys, locks the area row and sets the savepoint.
	/// </summary>
	/// <param name="area">The code of the area to publish for.</param>
	/// <param name="cancellationToken">Cancels the start.</param>
	/// <returns>A task with the open transaction, or the <c>Refresh.AreaBusy</c> failure when the lock timed out.</returns>
	Task<Result<IPublicationTransaction>> BeginAsync(AreaCode area, CancellationToken cancellationToken);
	#endregion
}
