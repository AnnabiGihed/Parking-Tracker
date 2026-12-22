namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The schedule of one refresh job of an area, as the admin overview shows it.
/// </summary>
/// <param name="Job">The refresh job: Daily, Roadworks, CityDocuments, CitySectors or VehicleModels.</param>
/// <param name="Cron">The cron expression of the schedule, read in Europe/Brussels time.</param>
/// <param name="Enabled">Whether the job runs on its schedule; a disabled job still runs when an admin asks.</param>
public sealed record AdminScheduleResponse(string Job, string Cron, bool Enabled);
