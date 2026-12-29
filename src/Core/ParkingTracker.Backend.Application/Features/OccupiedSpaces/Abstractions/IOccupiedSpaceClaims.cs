using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Takes, keeps and frees the occupied space of a parked car for the use cases that change the parking session, the consent or the
///              account (ADR-0054). Every change is staged for the unit of work of the caller.
/// </summary>
public interface IOccupiedSpaceClaims
{
	#region Methods
	/// <summary>
	/// Waits until no other request changes the space of the account. The caller enters before it reads the parking session or the consent,
	/// and leaves after its save, so a consent withdrawn during a save cannot leave a space behind.
	/// </summary>
	/// <param name="accountId">The identifier of the account.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>The entry; disposing it lets the next request in.</returns>
	Task<IDisposable> EnterAsync(Guid accountId, CancellationToken cancellationToken);

	/// <summary>
	/// Waits until no other request changes the space or the parked car of either of two accounts, for a change that touches both
	/// (ADR-0058). Never call the single entry while holding this one: the gate does not let the same request in twice.
	/// </summary>
	/// <param name="firstAccountId">The identifier of one account.</param>
	/// <param name="secondAccountId">The identifier of the other account.</param>
	/// <param name="cancellationToken">Cancels the waits.</param>
	/// <returns>The entry; disposing it lets the next requests in.</returns>
	Task<IDisposable> EnterAsync(Guid firstAccountId, Guid secondAccountId, CancellationToken cancellationToken);

	/// <summary>
	/// Stages the space of a parking session that is being saved. The space is shown only when the driver confirmed it, consents, and the
	/// position is a published parking space; otherwise the space held before is freed and the session is saved without one.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="session">The session being saved.</param>
	/// <param name="stored">The session that is stored, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>The identifier of the claim to store with the session, or <see langword="null"/> when the space is not shown.</returns>
	Task<Guid?> HoldAsync(UserAccountId accountId, ParkingSessionDocument session, AccountParkingSession? stored, CancellationToken cancellationToken);

	/// <summary>
	/// Stages the freeing of the space the account holds; an account without one changes nothing.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>A task that completes when the change is staged.</returns>
	Task ReleaseAsync(UserAccountId accountId, CancellationToken cancellationToken);
	#endregion
}
