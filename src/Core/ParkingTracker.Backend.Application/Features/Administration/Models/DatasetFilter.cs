using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the list of dataset snapshots is narrowed to: an area, a source and a status. A <see langword="null"/> narrows
///              nothing.
/// </summary>
/// <param name="Area">The area of the snapshots, or <see langword="null"/> for every area.</param>
/// <param name="Source">The source of the snapshots, or <see langword="null"/> for every source.</param>
/// <param name="Status">The status of the snapshots, or <see langword="null"/> for every status.</param>
public sealed record DatasetFilter(AreaCode? Area, SourceKind? Source, SnapshotStatus? Status);
