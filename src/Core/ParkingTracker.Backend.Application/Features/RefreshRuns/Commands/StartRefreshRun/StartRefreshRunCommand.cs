using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to start a refresh run of a job of an area: the first attempt of a scheduled date, or, with the identifier of the
///              failed or abandoned run, the next attempt of the same date. The answer names the run and the sources it must publish.
/// </summary>
/// <param name="AreaCode">The code of the area to refresh.</param>
/// <param name="Job">The refresh job.</param>
/// <param name="Trigger">What starts the run; not <see cref="RunTrigger.Retry"/>, which the retry identifier implies.</param>
/// <param name="ScheduledForDate">The Brussels date the run refreshes the data for.</param>
/// <param name="RetryOfRunId">The run to retry, or <see langword="null"/> for a first attempt.</param>
/// <param name="StuckAfter">How long a run of the same area and job may stay running before it counts as stuck and is abandoned by this start; <see langword="null"/> takes <see cref="StartRefreshRunCommandHandler.DefaultStuckAfter"/>.</param>
public sealed record StartRefreshRunCommand(string AreaCode, RefreshJob Job, RunTrigger Trigger, DateOnly ScheduledForDate, Guid? RetryOfRunId, TimeSpan? StuckAfter = null) : ICommand<StartedRun>;
