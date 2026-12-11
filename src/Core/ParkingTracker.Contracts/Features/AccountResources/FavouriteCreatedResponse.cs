namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of adding a favourite place: the identifier the server created and the new revision of the places document.
/// </summary>
/// <param name="Id">The identifier of the new favourite.</param>
/// <param name="Revision">The revision of the places document after the write.</param>
public sealed record FavouriteCreatedResponse(Guid Id, long Revision);
