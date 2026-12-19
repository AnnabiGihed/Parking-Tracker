namespace ParkingTracker.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tells whether the switches that ADR-0045 section 2 names allow an event now: the server's client configuration, the consent,
///              the parking alerts and the sign-in.
/// </summary>
public interface IAvailabilityEligibility
{
	#region Methods
	/// <summary>
	/// Checks the switches now.
	/// </summary>
	/// <param name="cancellationToken">Cancels the check.</param>
	/// <returns>A task with <see langword="true"/> when every switch allows an event.</returns>
	Task<bool> IsAllowedAsync(CancellationToken cancellationToken = default);
	#endregion
}
