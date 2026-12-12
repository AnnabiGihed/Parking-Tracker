namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that writes what the phone still owes the server (ADR-0043 section 5): the one pending write of the parked car. The host asks
///              for it when the network returns.
/// </summary>
public interface IPendingWriteFlusher
{
	#region Methods
	/// <summary>
	/// Writes the pending change, if any.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when nothing is pending afterwards.</returns>
	Task<bool> FlushAsync(CancellationToken cancellationToken = default);
	#endregion
}
