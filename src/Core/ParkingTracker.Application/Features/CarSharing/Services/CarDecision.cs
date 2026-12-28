using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The decision about the parked car, and whether it could be checked.
/// </summary>
/// <param name="Decision">The decision; a "cannot verify" one when it could not be checked.</param>
/// <param name="IsAnswered">Whether the place was checked. A car that was not checked keeps the alerts it has.</param>
public sealed record CarDecision(SpotDecision Decision, bool IsAnswered);
