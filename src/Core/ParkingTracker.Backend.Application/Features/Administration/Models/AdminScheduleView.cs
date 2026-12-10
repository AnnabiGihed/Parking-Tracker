using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The schedule of one refresh job of an area as the admin sees it.
/// </summary>
/// <param name="Job">The refresh job.</param>
/// <param name="Cron">The cron expression, read in Europe/Brussels time.</param>
/// <param name="Enabled">Whether the job runs on its schedule.</param>
public sealed record AdminScheduleView(RefreshJob Job, string Cron, bool Enabled);
