using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The engine of a host that has none: the jobs, and the API while sharing is switched off, which then never loads the
///              real one.
/// </summary>
public sealed class UnavailableDecisionEngine : IPublishedDecisionEngine
{
	#region IPublishedDecisionEngine Implementation
	/// <inheritdoc />
	public Task<Result<SpotDecision>> DecideAsync(CardDocument? card, GeoPoint point, double? accuracyMeters, CancellationToken cancellationToken)
	{
		return Task.FromResult(Result.Failure<SpotDecision>(CarShareErrors.AnswerUnavailable));
	}
	#endregion
}
