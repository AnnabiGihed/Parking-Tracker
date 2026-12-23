using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The consent of the account to show the exact space of its parked car to every signed-in user (ADR-0054), kept by the server.
///              It is separate from the anonymous sharing of <c>IAvailabilityConsent</c>. The phone holds the last value in memory only; the
///              server decides on its own copy whether a car is shown.
/// </summary>
public interface IOccupiedSpaceConsent
{
	#region Properties
	/// <summary>
	/// Gets whether the account consents, or <see langword="null"/> when the phone does not know: nothing was read yet, the account
	/// changed, or the answer to a given consent was lost.
	/// </summary>
	bool? IsOn { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Reads the consent from the server, whatever the phone knew.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with a success when <see cref="IsOn"/> is known, or the failure of the call, in which case what the phone knew stays.</returns>
	Task<Result> RefreshAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Gives the consent under the current version of the privacy notice. Call it only after the driver saw what others can see.
	/// </summary>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with a success when the server stored it, or the failure of the call.</returns>
	Task<Result> GiveAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Withdraws the consent, which also frees the space the server shows. It always calls the server, because another phone of the
	/// account may have given the consent.
	/// </summary>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with a success when the consent is off, or the failure of the call, in which case the car may still be shown.</returns>
	Task<Result> WithdrawAsync(CancellationToken cancellationToken = default);
	#endregion

	#region Events
	/// <summary>
	/// Occurs when <see cref="IsOn"/> may have changed; it can be raised from any thread.
	/// </summary>
	event EventHandler? Changed;
	#endregion
}
