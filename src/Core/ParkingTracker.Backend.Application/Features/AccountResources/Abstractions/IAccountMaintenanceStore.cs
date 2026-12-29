namespace ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the set-based work of the daily account maintenance (ADR-0043): the clearing of the forgotten parking sessions and of the
///              expired codes of shared cars (ADR-0058).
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

	/// <summary>
	/// Deletes the shares that hold only a code that has expired; a car with a second person holds no code.
	/// </summary>
	/// <param name="now">The current moment, in UTC.</param>
	/// <param name="cancellationToken">Cancels the delete.</param>
	/// <returns>The number of codes deleted.</returns>
	Task<int> DeleteExpiredCarShareCodesAsync(DateTimeOffset now, CancellationToken cancellationToken);
	#endregion
}
