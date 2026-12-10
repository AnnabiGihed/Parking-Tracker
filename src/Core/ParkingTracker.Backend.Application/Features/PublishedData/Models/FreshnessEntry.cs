using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The freshness of one source of one area as an answer carries it (architecture 5.3): which dataset was used, when it was
///              last verified against upstream and whether that is within the maximum age of the source.
/// </summary>
/// <param name="Area">The area the dataset belongs to.</param>
/// <param name="Source">The source of the dataset.</param>
/// <param name="VerifiedAtUtc">When the dataset was last verified, in UTC, or <see langword="null"/> when nothing was published.</param>
/// <param name="Status">Fresh, stale, failing or missing.</param>
public sealed record FreshnessEntry(AreaCode Area, SourceKind Source, DateTime? VerifiedAtUtc, FreshnessStatus Status);
