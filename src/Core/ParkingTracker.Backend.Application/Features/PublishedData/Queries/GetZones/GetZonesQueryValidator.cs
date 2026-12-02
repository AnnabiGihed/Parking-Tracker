using ParkingTracker.Backend.Application.Features.PublishedData.Services;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetZonesQuery"/> whose bounding box is missing, malformed, outside Brussels or too large
///              (see <see cref="BoundingBoxText"/>).
/// </summary>
public sealed class GetZonesQueryValidator : BoundingBoxQueryValidator<GetZonesQuery>
{
}
