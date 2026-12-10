using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The schedule of one refresh job of one area.
/// </summary>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Job">The refresh job.</param>
/// <param name="Cron">The cron expression, read in Europe/Brussels time.</param>
/// <param name="Enabled">Whether the job runs.</param>
public sealed record RefreshScheduleEntry(string AreaCode, RefreshJob Job, string Cron, bool Enabled);
