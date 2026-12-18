namespace ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the set-based work of the daily account maintenance (ADR-0043): the clearing of the forgotten parking sessions.
///              It does not read a document, so it does not need the key.
/// </summary>
public interface IAccountMaintenanceStore
{
	#region Methods
	/// <summary>
	/// Clears every parking session that was last written before a day: the row stays as a tombstone with a higher revision, so a
	/// session that is created again never repeats a revision a client may hold.
	/// </summary>
	/// <param name="writtenBefore">The sessions last written before this day are cleared.</param>
	/// <param name="today">The day of the clearing, recorded as the day of the last write of the tombstone.</param>
	/// <param name="cancellationToken">Cancels the delete.</param>
	/// <returns>The number of sessions cleared.</returns>
	Task<int> ClearStaleParkingSessionsAsync(DateOnly writtenBefore, DateOnly today, CancellationToken cancellationToken);
	#endregion
}
