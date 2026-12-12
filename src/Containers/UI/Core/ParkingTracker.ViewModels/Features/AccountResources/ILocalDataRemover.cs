namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that deletes what the phone still holds of the driver's data after the server confirmed the move (ADR-0043 section 6): the
///              device database with its journal files, the key of the database, the keys of the earlier versions and their migration markers, and
///              the storage of the web view. The host implements it, because it owns the files and the secure storage. The deletion is idempotent:
///              a second run finds nothing and succeeds.
/// </summary>
public interface ILocalDataRemover
{
	#region Methods
	/// <summary>
	/// Deletes every local copy of the driver's data.
	/// </summary>
	/// <param name="cancellationToken">Cancels the deletion.</param>
	/// <returns>A task with <see langword="true"/> when nothing is left, <see langword="false"/> when a file could not be removed and the deletion must be tried again.</returns>
	Task<bool> RemoveAsync(CancellationToken cancellationToken = default);
	#endregion
}
