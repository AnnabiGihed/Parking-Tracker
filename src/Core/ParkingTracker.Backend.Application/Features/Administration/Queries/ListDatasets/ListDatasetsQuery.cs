using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.ListDatasets;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the dataset snapshots, newest first, optionally narrowed to an area, a source and a status.
/// </summary>
/// <param name="Area">The code of the area, or <see langword="null"/> for every area.</param>
/// <param name="Source">The source, or <see langword="null"/> for every source.</param>
/// <param name="Status">The status, or <see langword="null"/> for every status.</param>
public sealed record ListDatasetsQuery(string? Area, SourceKind? Source, SnapshotStatus? Status) : IQuery<IReadOnlyList<DatasetSummary>>;
