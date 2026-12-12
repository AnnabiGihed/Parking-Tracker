using ParkingTracker.ViewModels.Features.ProfileSync;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The one-time move of the driver's data from the phone to the account resources (ADR-0043 section 6), as the profile sync starts it.
/// </summary>
public interface IAccountMove
{
	#region Methods
	/// <summary>
	/// Runs the move for the account the phone is bound to and that is signed in.
	/// </summary>
	/// <param name="ownerHash">The hash of the verified account.</param>
	/// <param name="cancellationToken">Cancels the move.</param>
	/// <returns>A task with <see cref="ProfileSyncState.Synced"/> when the data lives on the server and nothing is left on the phone, <see cref="ProfileSyncState.Offline"/> when the server could not be reached, or <see cref="ProfileSyncState.Error"/> when the server refused.</returns>
	Task<ProfileSyncState> RunAsync(string ownerHash, CancellationToken cancellationToken = default);
	#endregion
}
