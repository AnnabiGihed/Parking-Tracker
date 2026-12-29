using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the engine that says, with a card, whether a car may stand at a place (ADR-0058).
/// </summary>
public interface IPublishedDecisionEngine
{
	#region Methods
	/// <summary>
	/// Decides for a place, now.
	/// </summary>
	/// <param name="card">The card, or <see langword="null"/> for none, which is answered as an expired card.</param>
	/// <param name="point">The place.</param>
	/// <param name="accuracyMeters">The accuracy of the place, or <see langword="null"/> for a confirmed one.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the decision, or a failure when it cannot be worked out now.</returns>
	Task<Result<SpotDecision>> DecideAsync(CardDocument? card, GeoPoint point, double? accuracyMeters, CancellationToken cancellationToken);
	#endregion
}
