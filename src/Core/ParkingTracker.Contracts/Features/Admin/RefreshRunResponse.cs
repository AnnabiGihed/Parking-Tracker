namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One refresh run as the admin list shows it.
/// </summary>
/// <param name="Id">The identifier of the run.</param>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Job">The refresh job.</param>
/// <param name="Trigger">What started the run: Scheduled, Manual or Retry.</param>
/// <param name="Attempt">The attempt number for the scheduled date, from 1.</param>
/// <param name="ScheduledForDate">The Brussels date the run refreshes the data for.</param>
/// <param name="Status">Running, Succeeded, Failed or Abandoned.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="FinishedAt">When the run ended, or <see langword="null"/> while it runs.</param>
/// <param name="FailureCode">Why the run failed, or <see langword="null"/>.</param>
public sealed record RefreshRunResponse(Guid Id, string AreaCode, string Job, string Trigger, int Attempt, DateOnly ScheduledForDate, string Status, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, string? FailureCode);
