namespace ParkingTracker.Contracts.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The occupied spaces of a box (ADR-0054). A space that is not listed is not known to be free: only drivers who share are known.
/// </summary>
/// <param name="Spaces">The occupied spaces, ordered by place.</param>
public sealed record OccupiedSpacesResponse(IReadOnlyList<OccupiedSpaceResponse> Spaces);
