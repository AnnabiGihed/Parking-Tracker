using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One published dataset that a read drew from: the area, the snapshot it serves and when its content was last verified,
///              which the freshness check and the ETag of the answer need.
/// </summary>
/// <param name="Area">The code of the area.</param>
/// <param name="SnapshotId">The published snapshot.</param>
/// <param name="VerifiedAtUtc">When the content was last confirmed against upstream, in UTC.</param>
public sealed record PublishedSource(AreaCode Area, DatasetSnapshotId SnapshotId, DateTime VerifiedAtUtc);
