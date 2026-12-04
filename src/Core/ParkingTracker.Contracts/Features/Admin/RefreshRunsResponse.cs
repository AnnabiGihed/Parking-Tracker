namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One page of the refresh runs, newest first.
/// </summary>
/// <param name="Runs">The runs of the page.</param>
/// <param name="Page">The number of the page, from 1.</param>
/// <param name="PageSize">The most runs a page holds.</param>
/// <param name="Total">The number of runs of the whole list.</param>
public sealed record RefreshRunsResponse(IReadOnlyList<RefreshRunResponse> Runs, int Page, int PageSize, int Total);
