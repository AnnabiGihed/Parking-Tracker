using ParkingTracker.Application.Features.Availability.Models;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The consent of the account to share when it parks and leaves (ADR-0045 section 4), kept by the server with the version of the
///              notice that was accepted. The phone holds the last value it read in memory only. <see cref="Changed"/> occurs when the consent
///              was switched or the account changed, so that events still waiting are dropped.
/// </summary>
public interface IAvailabilityConsent
{
	#region Methods
	/// <summary>
	/// Tells whether the account consents now, from the last value read; reads it once when none is known.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with <see langword="true"/> when the account consents; <see langword="false"/> when it does not or the value cannot be read.</returns>
	Task<bool> IsOnAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the consent from the server, whatever the phone knew.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the consent, or the failure of the call, in which case what the phone knew stays.</returns>
	Task<Result<AvailabilityConsentState>> RefreshAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Switches the consent on, with the version of the notice that was shown, or off.
	/// </summary>
	/// <param name="isOn">Whether the account consents.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with a success when the server stored it, or the failure of the call, in which case the known value is unchanged.</returns>
	Task<Result> SetAsync(bool isOn, CancellationToken cancellationToken = default);
	#endregion

	#region Events
	/// <summary>
	/// Occurs when the consent was switched, or the data of the account was reset (sign-out, sign-in, deletion); it can be raised from any thread.
	/// </summary>
	event EventHandler? Changed;
	#endregion
}
