using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The areas a bounding box touches and the published outlines dataset that told so. A box answer checks the freshness
///              of the outlines and of exactly these areas, so the outlines belong to the answer.
/// </summary>
/// <param name="Outlines">The published outlines dataset, or <see langword="null"/> when none is published.</param>
/// <param name="Areas">The codes of the areas whose outline the box touches, ordered by code; empty when the box is outside the region or no outlines are published.</param>
public sealed record TouchedAreas(PublishedSource? Outlines, IReadOnlyList<AreaCode> Areas);
