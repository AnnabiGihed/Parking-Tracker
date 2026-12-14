namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One favourite place of the places document, with the identifier the server gave it.
/// </summary>
/// <param name="Id">The identifier the server created when the favourite was added.</param>
/// <param name="Label">The name the user gave the place, or <see langword="null"/>.</param>
/// <param name="Latitude">The latitude in degrees, inside the Brussels box.</param>
/// <param name="Longitude">The longitude in degrees, inside the Brussels box.</param>
/// <param name="AddressText">The address as the user saw it, or <see langword="null"/>.</param>
public sealed record FavouriteDocument(Guid Id, string? Label, double Latitude, double Longitude, string? AddressText);
