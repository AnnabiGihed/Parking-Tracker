namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangePlaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The result of a change of the places: the revision of the document after the write and, for an added favourite, the
///              identifier the server created.
/// </summary>
/// <param name="Revision">The revision of the places document after the write.</param>
/// <param name="CreatedId">The identifier of the favourite that was added, or <see langword="null"/> for any other change.</param>
public sealed record ChangePlacesResponse(long Revision, Guid? CreatedId);
