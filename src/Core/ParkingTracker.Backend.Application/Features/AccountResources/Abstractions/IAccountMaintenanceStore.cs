using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the set-based work of the daily account maintenance (ADR-0043): which profiles still have to be split into the
///              account resources, which moved payloads are past their 30 days and due to be reduced to the vehicle, which profile failed
///              today, and how many forgotten parking sessions are cleared. None of it reads a document, so none needs the key.
/// </summary>
public interface IAccountMaintenanceStore
{
	#region Methods
	/// <summary>
	/// Lists the accounts whose profile was never split, or has a higher revision than the one that was split.
	/// </summary>
	/// <param name="today">The day of the pass; a profile that failed today is left out.</param>
	/// <param name="limit">The most accounts to return.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The account identifiers, the profiles that never failed first and then the one that failed longest ago; empty when nothing has to be split.</returns>
	Task<IReadOnlyList<UserAccountId>> ListProfilesToSplitAsync(DateOnly today, int limit, CancellationToken cancellationToken);

	/// <summary>
	/// Lists the accounts whose profile was split before a day and whose payload was not reduced since.
	/// </summary>
	/// <param name="movedBefore">The profiles split before this day are due.</param>
	/// <param name="today">The day of the pass; a profile that failed today is left out.</param>
	/// <param name="limit">The most accounts to return.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The account identifiers, the profiles that never failed first and then the one that failed longest ago; empty when nothing is due.</returns>
	Task<IReadOnlyList<UserAccountId>> ListProfilesToReduceAsync(DateOnly movedBefore, DateOnly today, int limit, CancellationToken cancellationToken);

	/// <summary>
	/// Records that the maintenance failed to split or reduce a profile today, so the next lists of the day leave it out and the others
	/// get their turn.
	/// </summary>
	/// <param name="accountId">The account of the profile.</param>
	/// <param name="today">The day of the failure.</param>
	/// <param name="cancellationToken">Cancels the update.</param>
	/// <returns>A task that completes when the day is recorded.</returns>
	Task RecordMaintenanceFailureAsync(UserAccountId accountId, DateOnly today, CancellationToken cancellationToken);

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
