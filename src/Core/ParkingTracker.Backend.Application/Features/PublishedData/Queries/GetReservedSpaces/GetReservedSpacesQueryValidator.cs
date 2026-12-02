using ParkingTracker.Backend.Application.Features.PublishedData.Services;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReservedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rejects a <see cref="GetReservedSpacesQuery"/> whose bounding box is missing, malformed, outside Brussels or too large
///              (see <see cref="BoundingBoxText"/>).
/// </summary>
public sealed class GetReservedSpacesQueryValidator : BoundingBoxQueryValidator<GetReservedSpacesQuery>
{
}
