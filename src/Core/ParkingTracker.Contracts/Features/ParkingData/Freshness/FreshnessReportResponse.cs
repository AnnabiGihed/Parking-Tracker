namespace ParkingTracker.Contracts.Features.ParkingData.Freshness;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The freshness of every source of every area, the answer of the freshness endpoint; unlike a data answer it is sent whatever the status.
/// </summary>
/// <param name="Entries">One entry per area and source, ordered by area code and source.</param>
public sealed record FreshnessReportResponse(IReadOnlyList<FreshnessEntryResponse> Entries);
