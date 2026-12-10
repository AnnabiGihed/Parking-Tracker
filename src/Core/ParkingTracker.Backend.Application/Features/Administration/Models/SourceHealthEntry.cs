using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How an upstream service behaved over a period: how many of its fetches got an answer and how long they took.
/// </summary>
/// <param name="Source">The source, which names the upstream service behind it.</param>
/// <param name="Fetches">The number of fetches in the period.</param>
/// <param name="SuccessRate">The share of the fetches that did not fail, from 0 to 1.</param>
/// <param name="MedianDurationMs">The median duration of the fetches in milliseconds.</param>
public sealed record SourceHealthEntry(SourceKind Source, int Fetches, double SuccessRate, int MedianDurationMs);
