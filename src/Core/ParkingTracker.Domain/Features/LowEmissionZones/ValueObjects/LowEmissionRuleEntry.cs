namespace ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One published row of the rules of the Brussels low-emission zone: the rule and the day it was read.
/// </summary>
/// <param name="ReadOn">The day the rule was read.</param>
/// <param name="Rule">The rule.</param>
public sealed record LowEmissionRuleEntry(DateOnly ReadOn, LowEmissionRule Rule);
