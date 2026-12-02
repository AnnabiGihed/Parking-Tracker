using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Infrastructure.Upstream.Features.PaidHours;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A parking rule that has a zone code and is not switched off, read without looking at the clock. The validity
///              dates stay as the ISO 8601 text of the source so that <see cref="ParkingRuleParser.InForce"/> can compare them
///              with any moment.
/// </summary>
/// <param name="Code">Zone code of the rule.</param>
/// <param name="Rule">The rule itself.</param>
/// <param name="ActiveFrom">ISO text of the moment the rule starts, or <see langword="null"/>.</param>
/// <param name="DisabledOn">ISO text of the moment the rule stops, or <see langword="null"/>.</param>
public sealed record ParkingRuleCandidate(string Code, ParkingRule Rule, string? ActiveFrom, string? DisabledOn);
