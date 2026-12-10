using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One dataset snapshot as the admin list shows it: its rows, where it is in its life and, when a guard refused it, why.
/// </summary>
/// <param name="Id">The identifier of the snapshot.</param>
/// <param name="AreaCode">The code of the area.</param>
/// <param name="Source">The source of the rows.</param>
/// <param name="Status">The status of the snapshot.</param>
/// <param name="RowCount">The number of rows.</param>
/// <param name="FetchedAtUtc">When the rows were fetched, in UTC.</param>
/// <param name="RejectionCode">Why the snapshot was refused, or <see langword="null"/> when it never was.</param>
public sealed record DatasetSummary(Guid Id, string AreaCode, SourceKind Source, SnapshotStatus Status, int RowCount, DateTime FetchedAtUtc, string? RejectionCode);
