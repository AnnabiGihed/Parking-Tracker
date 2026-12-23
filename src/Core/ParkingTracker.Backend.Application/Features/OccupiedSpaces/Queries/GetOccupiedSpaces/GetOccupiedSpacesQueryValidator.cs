using ParkingTracker.Backend.Application.Features.PublishedData.Services;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Queries.GetOccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Checks the box of <see cref="GetOccupiedSpacesQuery"/> with the limits every map layer has.
/// </summary>
public sealed class GetOccupiedSpacesQueryValidator : BoundingBoxQueryValidator<GetOccupiedSpacesQuery>
{
}
