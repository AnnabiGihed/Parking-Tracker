using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One coverage area as the admin overview shows it: its kind, the schedule of each of its jobs and the freshness of
///              each of its sources.
/// </summary>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Kind">What the area covers.</param>
/// <param name="Schedules">The schedule of each job that has one, ordered by job.</param>
/// <param name="Sources">The freshness of each source the area publishes, ordered by source.</param>
public sealed record AdminAreaView(string AreaCode, AreaKind Kind, IReadOnlyList<AdminScheduleView> Schedules, IReadOnlyList<FreshnessEntry> Sources);
