using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parking rule of one zone code that is in force at the moment a query asked for.
/// </summary>
/// <param name="Code">The zone code.</param>
/// <param name="Rule">The rule in force.</param>
public sealed record ParkingRuleInForce(string Code, ParkingRule Rule);
