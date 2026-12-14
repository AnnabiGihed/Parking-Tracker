namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The saved places of the account (ADR-0043): one home, one work place and at most 50 favourites, under one revision. It is read as a whole and changed one place at a time.
/// </summary>
/// <param name="Home">The home, or <see langword="null"/> when it is not set.</param>
/// <param name="Work">The work place, or <see langword="null"/> when it is not set.</param>
/// <param name="Favourites">The favourite places in the order they were added, at most 50.</param>
public sealed record PlacesDocument(PlaceDocument? Home, PlaceDocument? Work, IReadOnlyList<FavouriteDocument> Favourites);
