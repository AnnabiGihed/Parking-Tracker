using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to <c>POST /api/v1/availability/events</c>: one event of the signed-in driver, with the version of the app in the
///              <c>X-App-Version</c> header. The body holds the kind and the segment key only.
/// </summary>
public interface IAvailabilityEventClient
{
	#region Methods
	/// <summary>
	/// Sends one event.
	/// </summary>
	/// <param name="kind">Whether the car parked or left.</param>
	/// <param name="segment">The key of the street segment.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with what became of the event; it never throws for a failed call.</returns>
	Task<AvailabilityPostOutcome> PostEventAsync(ContributionKind kind, string segment, CancellationToken cancellationToken = default);
	#endregion
}
