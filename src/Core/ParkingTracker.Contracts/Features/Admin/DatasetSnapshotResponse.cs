namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One dataset snapshot as the admin list shows it.
/// </summary>
/// <param name="Id">The identifier of the snapshot.</param>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Source">The source of the rows.</param>
/// <param name="Status">Staged, Validated, Published, Rejected or Superseded.</param>
/// <param name="RowCount">The number of rows.</param>
/// <param name="FetchedAt">When the rows were fetched.</param>
/// <param name="RejectionCode">Why the snapshot was refused, or <see langword="null"/> when it never was.</param>
public sealed record DatasetSnapshotResponse(Guid Id, string AreaCode, string Source, string Status, int RowCount, DateTimeOffset FetchedAt, string? RejectionCode);
