namespace ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of the low-emission zone check for one vehicle.
/// </summary>
/// <param name="Outcome">What the app can say.</param>
/// <param name="Until">For <see cref="LowEmissionOutcome.Allowed"/>, the last day that is certain, or <see langword="null"/> when no end is set; otherwise <see langword="null"/>.</param>
/// <param name="RulesReadOn">The day the rules were read, or <see langword="null"/> when the rules are not available.</param>
public sealed record LowEmissionAccess(LowEmissionOutcome Outcome, DateOnly? Until, DateOnly? RulesReadOn);
