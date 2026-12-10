using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One refresh run as the admin list shows it: what ran, why, how it ended and when.
/// </summary>
/// <param name="Id">The identifier of the run.</param>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Job">The refresh job.</param>
/// <param name="Trigger">What started the run.</param>
/// <param name="Attempt">The attempt number for the scheduled date, from 1.</param>
/// <param name="ScheduledForDate">The Brussels date the run refreshes the data for.</param>
/// <param name="Status">Where the run is or how it ended.</param>
/// <param name="StartedAtUtc">When the run started, in UTC.</param>
/// <param name="FinishedAtUtc">When the run ended, in UTC, or <see langword="null"/> while it runs.</param>
/// <param name="FailureCode">Why the run failed, or <see langword="null"/>.</param>
public sealed record RunSummary(
	Guid Id,
	string AreaCode,
	RefreshJob Job,
	RunTrigger Trigger,
	int Attempt,
	DateOnly ScheduledForDate,
	RunStatus Status,
	DateTime StartedAtUtc,
	DateTime? FinishedAtUtc,
	string? FailureCode);
