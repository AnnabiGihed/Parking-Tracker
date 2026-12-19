using ParkingTracker.Backend.Application.Features.Availability.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailabilityTotals;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the region-wide daily totals of spot availability for the admin app (ADR-0045 section 3): events received, events
///              counted and segments published, newest day first. There is no figure per segment, area or account.
/// </summary>
/// <param name="Days">The number of days to look back, from 1 to <see cref="GetAvailabilityTotalsQueryValidator.MaximumDays"/>, which is also the default.</param>
public sealed record GetAvailabilityTotalsQuery(int Days = GetAvailabilityTotalsQueryValidator.MaximumDays) : IQuery<IReadOnlyList<DailyTotal>>;
