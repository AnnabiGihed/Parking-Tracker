using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What staging the rows of a snapshot returns: how many rows were written and the hash of their canonical encoding, the two
///              values the aggregates need to publish the snapshot (<c>DatasetSnapshot.Stage</c>, <c>CoverageArea.PublishDataset</c>).
/// </summary>
/// <param name="RowCount">The number of rows written.</param>
/// <param name="ContentHash">The SHA-256 of the canonical encoding of the rows, in the order they were written.</param>
public sealed record StagedRows(int RowCount, ContentHash ContentHash);
