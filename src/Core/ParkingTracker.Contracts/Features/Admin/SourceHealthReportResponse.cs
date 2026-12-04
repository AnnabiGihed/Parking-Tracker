namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The behaviour of the upstream services over the last days.
/// </summary>
/// <param name="Days">The number of days the report looks back.</param>
/// <param name="Sources">One entry per source with a fetch in the period, ordered by source.</param>
public sealed record SourceHealthReportResponse(int Days, IReadOnlyList<SourceHealthResponse> Sources);
