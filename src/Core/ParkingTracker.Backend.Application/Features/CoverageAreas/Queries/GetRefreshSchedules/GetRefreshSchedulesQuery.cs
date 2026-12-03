using ParkingTracker.Backend.Application.Features.CoverageAreas.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Queries.GetRefreshSchedules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the schedule of every refresh job of every coverage area, which the jobs host registers as recurring jobs.
/// </summary>
public sealed record GetRefreshSchedulesQuery : IQuery<IReadOnlyList<RefreshScheduleEntry>>;
