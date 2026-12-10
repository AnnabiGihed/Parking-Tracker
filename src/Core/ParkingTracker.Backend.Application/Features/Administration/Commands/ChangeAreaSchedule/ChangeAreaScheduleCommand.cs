using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.ChangeAreaSchedule;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to change the schedule of one refresh job of an area: the cron expression, read in Europe/Brussels time, and
///              whether the job runs on its schedule. Setting the schedule the job already has changes nothing.
/// </summary>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Job">The refresh job.</param>
/// <param name="Cron">The cron expression, five or six fields.</param>
/// <param name="Enabled">Whether the job runs on its schedule.</param>
public sealed record ChangeAreaScheduleCommand(string AreaCode, RefreshJob Job, string Cron, bool Enabled) : ICommand;
