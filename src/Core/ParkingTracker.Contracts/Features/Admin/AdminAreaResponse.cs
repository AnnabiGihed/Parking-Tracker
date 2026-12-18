using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One coverage area of the admin overview: its kind, the schedule of each of its jobs and the freshness of each of its sources.
/// </summary>
/// <param name="AreaCode">The code of the area, for example <c>ixelles</c> or <c>region</c>.</param>
/// <param name="Kind">What the area covers: Region or Municipality.</param>
/// <param name="Schedules">The schedule of each job that has one, ordered by job.</param>
/// <param name="Sources">The freshness of each source the area publishes, ordered by source.</param>
public sealed record AdminAreaResponse(string AreaCode, string Kind, IReadOnlyList<AdminScheduleResponse> Schedules, IReadOnlyList<FreshnessEntryResponse> Sources);
