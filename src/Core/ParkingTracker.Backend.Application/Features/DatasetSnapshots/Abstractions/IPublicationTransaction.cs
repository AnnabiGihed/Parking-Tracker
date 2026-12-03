namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One open publication transaction. Disposing it without a commit rolls everything back.
/// </summary>
public interface IPublicationTransaction : IAsyncDisposable
{
	#region Methods
	/// <summary>
	/// Removes the rows copied since the transaction began; the lock on the area stays.
	/// </summary>
	/// <param name="cancellationToken">Cancels the rollback.</param>
	/// <returns>A task that completes when the rows are gone.</returns>
	Task DiscardRowsAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Commits the transaction; the deferred keys are checked now.
	/// </summary>
	/// <param name="cancellationToken">Cancels the commit.</param>
	/// <returns>A task that completes when the transaction is committed.</returns>
	Task CommitAsync(CancellationToken cancellationToken);
	#endregion
}
