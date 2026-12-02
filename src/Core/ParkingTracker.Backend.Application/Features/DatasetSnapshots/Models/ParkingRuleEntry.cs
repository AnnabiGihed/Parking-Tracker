using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One parking rule as the rule table stores it: the zone code it applies to, the rule itself, and the texts upstream gave
///              for when it becomes active and when it is disabled, which the server keeps as text and the time filter of the parser
///              reads.
/// </summary>
/// <param name="Code">The code of the zone the rule applies to.</param>
/// <param name="Rule">The rule.</param>
/// <param name="ActiveFrom">The text upstream gave for when the rule becomes active, or <see langword="null"/>.</param>
/// <param name="DisabledOn">The text upstream gave for when the rule is disabled, or <see langword="null"/>.</param>
public sealed record ParkingRuleEntry(string Code, ParkingRule Rule, string? ActiveFrom, string? DisabledOn);
