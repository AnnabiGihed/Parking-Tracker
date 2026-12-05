using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.AreAllMunicipalRunsSucceeded;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks whether every municipality with an enabled daily schedule has a daily run that succeeded for a date, which is when
///              the shared dead-man check of the municipalities is pinged.
/// </summary>
/// <param name="ScheduledForDate">The Brussels date the runs refresh the data for.</param>
public sealed record AreAllMunicipalRunsSucceededQuery(DateOnly ScheduledForDate) : IQuery<bool>;
