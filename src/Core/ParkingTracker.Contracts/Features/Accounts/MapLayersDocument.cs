namespace ParkingTracker.Contracts.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The map layers of the preferences (ADR-0043): which ones the account switched on.
/// </summary>
/// <param name="Streets">Where the card works, per street.</param>
/// <param name="Spaces">Individual parking spaces and reserved spaces.</param>
/// <param name="Works">Roadworks and traffic events.</param>
/// <param name="CarParks">Public car parks.</param>
/// <param name="Chargers">Charging points for electric vehicles.</param>
public sealed record MapLayersDocument(bool Streets, bool Spaces, bool Works, bool CarParks, bool Chargers);
