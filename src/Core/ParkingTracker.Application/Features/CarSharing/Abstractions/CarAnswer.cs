using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the server says about the parked car of a shared car, decided with the card of the owner, which is never part of it (ADR-0058).
/// </summary>
/// <param name="ParkedAt">When the car the answer is about was parked.</param>
/// <param name="Verdict">The verdict.</param>
/// <param name="PaidHoursVerdict">The verdict during paid hours when nobody pays now, or <see langword="null"/>.</param>
/// <param name="Rule">The parking rule of the place, or <see langword="null"/>.</param>
/// <param name="Cautions">The codes of what to watch out for.</param>
public sealed record CarAnswer(DateTimeOffset ParkedAt, Verdict Verdict, Verdict? PaidHoursVerdict, ParkingRule? Rule, IReadOnlyList<string> Cautions);
