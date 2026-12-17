namespace ParkingTracker.ViewModels.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What <see cref="LeftoverDataCleanup"/> needs from the phone to delete the data of the releases that kept the driver's data
///              on it (ADR-0043 section 6): the device database with its journal files, the key of its fields in the secure storage and the
///              web storage of the first version. The host implements it, because those are files and platform APIs that tests cannot reach.
/// </summary>
public interface ILeftoverPlatformData
{
	#region Methods
	/// <summary>
	/// Deletes the leftover files and platform storage; what does not exist is already gone.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with <see langword="true"/> when everything is gone, <see langword="false"/> when a file could not be deleted and the deletion must be tried again.</returns>
	Task<bool> RemoveAsync(CancellationToken cancellationToken = default);
	#endregion
}
