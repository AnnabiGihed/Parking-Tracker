using ParkingTracker.Backend.Application.Features.Availability.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.CleanUpCounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to delete the counters older than 24 hours and the daily totals older than 30 days (ADR-0045 section 5). The hourly job
///              sends it; running it again changes nothing.
/// </summary>
public sealed record CleanUpAvailabilityCountsCommand : ICommand<DeletedCounts>;
