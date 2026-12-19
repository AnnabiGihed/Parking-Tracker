using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What one rebuild asks the store to write: the segments the build produced, the areas it rebuilt, and the two days that
///              drive the retirement of the keys no longer produced. Only the keys of a rebuilt area are retired, so an area whose zones
///              are not published at the moment keeps its segments.
/// </summary>
/// <param name="Produced">The segments the build produced, for every rebuilt area.</param>
/// <param name="RebuiltAreas">The codes of the areas that were rebuilt.</param>
/// <param name="Today">The day of the rebuild (UTC), written as the retirement day of the keys no longer produced.</param>
/// <param name="DeleteRetiredBefore">The segments retired before this day are deleted.</param>
public sealed record SegmentChanges(IReadOnlyList<AvailabilitySegment> Produced, IReadOnlyList<string> RebuiltAreas, DateOnly Today, DateOnly DeleteRetiredBefore);
