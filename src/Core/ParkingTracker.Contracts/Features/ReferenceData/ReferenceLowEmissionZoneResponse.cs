namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rules of the Brussels low-emission zone for passenger cars. They are information for the driver, not a legal
///              statement.
/// </summary>
/// <param name="RulesReadOn">The day the rules were read from the official site, lez.brussels.</param>
/// <param name="Rules">One row per fuel group and standard step.</param>
public sealed record ReferenceLowEmissionZoneResponse(DateOnly RulesReadOn, IReadOnlyList<ReferenceLowEmissionRuleResponse> Rules);
