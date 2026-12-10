using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.ShadowCompare.Features.Engines;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What one engine answered at one point: the decision and the messages of the source failures it met on the way.
/// </summary>
/// <param name="Decision">The decision of the engine.</param>
/// <param name="Failures">The messages of the source failures the engine met.</param>
public sealed record EngineAnswer(SpotDecision Decision, IReadOnlyList<string> Failures);
