using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetParkingRules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the parking rules in force at a moment (architecture 5.5), those of one zone code or all of them.
/// </summary>
/// <param name="Code">The zone code, or <see langword="null"/> for every rule.</param>
/// <param name="At">The moment the rules must be in force at, as ISO 8601 text, or <see langword="null"/> for now.</param>
public sealed record GetParkingRulesQuery(string? Code, string? At) : IQuery<DataAnswer<ParkingRuleInForce>>;
