namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How one upstream service behaved over the period of the report.
/// </summary>
/// <param name="Source">The source, which names the upstream service behind it.</param>
/// <param name="Fetches">The number of fetches in the period.</param>
/// <param name="SuccessRate">The share of the fetches that got an answer, from 0 to 1.</param>
/// <param name="MedianDurationMs">The median duration of the fetches, in milliseconds.</param>
public sealed record SourceHealthResponse(string Source, int Fetches, double SuccessRate, int MedianDurationMs);
