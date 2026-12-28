namespace ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The published rules of the Brussels low-emission zone and the day they were read from the official site.
/// </summary>
/// <param name="ReadOn">The day the rules were read.</param>
/// <param name="Rules">The rules; a step without a row is unknown.</param>
public sealed record LowEmissionRules(DateOnly ReadOn, IReadOnlyList<LowEmissionRule> Rules);
