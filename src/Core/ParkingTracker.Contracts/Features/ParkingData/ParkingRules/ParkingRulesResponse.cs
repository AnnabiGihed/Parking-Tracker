using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.ParkingRules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parking rules in force at a moment with the freshness of their dataset.
/// </summary>
/// <param name="Rules">The rules in force, ordered by code.</param>
/// <param name="At">The moment the rules are in force at, in Brussels time.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record ParkingRulesResponse(IReadOnlyList<ParkingRuleResponse> Rules, DateTimeOffset At, IReadOnlyList<FreshnessEntryResponse> Freshness);
