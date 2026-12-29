using ParkingTracker.Contracts.Features.ParkingData.ParkingRules;

namespace ParkingTracker.Contracts.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Whether the shared car may stand where it is, for its second person (ADR-0058). It holds no reason, no card and nothing
///              about the owner.
/// </summary>
/// <param name="ParkedAt">When the car was parked; the answer is for that car only.</param>
/// <param name="DecidedAt">When the answer was worked out.</param>
/// <param name="Verdict">The verdict, as the app names it; "check your card" is given as <c>CheckSigns</c>.</param>
/// <param name="PaidHoursVerdict">When the verdict is <c>FreeNow</c>, the verdict during paid hours; otherwise <see langword="null"/>.</param>
/// <param name="Rule">The tariff of the street, or <see langword="null"/> when there is none.</param>
/// <param name="Cautions">The cautions, from <see cref="CarAnswerCautions"/>.</param>
public sealed record CarAnswerResponse(DateTimeOffset ParkedAt, DateTimeOffset DecidedAt, string Verdict, string? PaidHoursVerdict, ParkingRuleResponse? Rule, IReadOnlyList<string> Cautions);
