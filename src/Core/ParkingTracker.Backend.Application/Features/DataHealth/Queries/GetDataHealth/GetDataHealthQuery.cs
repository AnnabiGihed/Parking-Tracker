using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.DataHealth.Queries.GetDataHealth;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the freshness of every required source of every coverage area, which the anonymous <c>/health/data</c>
///              endpoint turns into one answer for the monitor.
/// </summary>
public sealed record GetDataHealthQuery : IQuery<IReadOnlyList<FreshnessEntry>>;
