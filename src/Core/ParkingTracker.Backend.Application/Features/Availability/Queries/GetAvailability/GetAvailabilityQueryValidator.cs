using ParkingTracker.Backend.Application.Features.PublishedData.Services;

namespace ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetAvailabilityQuery"/> whose bounding box is missing, malformed, outside Brussels or larger than the box of the zones
///              (see <see cref="BoundingBoxText"/>), so a reader cannot scan the region faster than the map does.
/// </summary>
public sealed class GetAvailabilityQueryValidator : BoundingBoxQueryValidator<GetAvailabilityQuery>
{
}
