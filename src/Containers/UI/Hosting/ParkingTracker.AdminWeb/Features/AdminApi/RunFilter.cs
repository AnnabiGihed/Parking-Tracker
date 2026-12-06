namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The filters and the page of the refresh run list, as the API's <c>refresh-runs</c> endpoint takes them.
/// </summary>
/// <param name="Area">The area code to narrow to, or <see langword="null"/> for every area.</param>
/// <param name="Status">Running, Succeeded, Failed or Abandoned; <see langword="null"/> for every status.</param>
/// <param name="From">The earliest start, inclusive, or <see langword="null"/>.</param>
/// <param name="To">The latest start, exclusive, or <see langword="null"/>.</param>
/// <param name="Page">The page number, from 1.</param>
public sealed record RunFilter(string? Area = null, string? Status = null, DateTimeOffset? From = null, DateTimeOffset? To = null, int Page = 1);
