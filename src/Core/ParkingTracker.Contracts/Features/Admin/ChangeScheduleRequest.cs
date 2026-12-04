namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The body of the change of a schedule: the new cron expression and whether the job runs on it.
/// </summary>
/// <param name="Cron">The cron expression, five or six fields, read in Europe/Brussels time.</param>
/// <param name="Enabled">Whether the job runs on its schedule.</param>
public sealed record ChangeScheduleRequest(string Cron, bool Enabled);
