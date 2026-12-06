namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The filters of the dataset snapshot list, as the API's <c>datasets</c> endpoint takes them.
/// </summary>
/// <param name="Area">The area code to narrow to, or <see langword="null"/> for every area.</param>
/// <param name="Source">The source to narrow to, or <see langword="null"/> for every source.</param>
/// <param name="Status">Staged, Validated, Published, Rejected or Superseded; <see langword="null"/> for every status.</param>
public sealed record DatasetFilter(string? Area = null, string? Source = null, string? Status = null);
