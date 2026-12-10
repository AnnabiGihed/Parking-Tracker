using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The outcome and duration of one fetch, the raw sample the source health of the admin is computed from.
/// </summary>
/// <param name="Source">The source.</param>
/// <param name="Succeeded">Whether the fetch got an answer from upstream, whether the data was published, unchanged or refused.</param>
/// <param name="DurationMs">How long the fetch took, in milliseconds.</param>
public sealed record SourceFetchSample(SourceKind Source, bool Succeeded, int DurationMs);
