using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One open problem of the data pipeline that an admin should look at.
/// </summary>
/// <param name="Kind">What kind of problem it is.</param>
/// <param name="AreaCode">The code of the area it concerns.</param>
/// <param name="Source">The source it concerns, or <see langword="null"/> for a failed run of a job.</param>
/// <param name="Job">The refresh job it concerns, or <see langword="null"/> when it does not concern one.</param>
/// <param name="Reference">The identifier of the run or the snapshot it concerns, or <see langword="null"/> for an unfresh source.</param>
/// <param name="Detail">What is wrong, free of private data.</param>
/// <param name="SinceUtc">Since when it has been wrong, in UTC, or <see langword="null"/> for a source that was never published.</param>
public sealed record AdminAlert(AlertKind Kind, string AreaCode, SourceKind? Source, RefreshJob? Job, Guid? Reference, string Detail, DateTime? SinceUtc);
