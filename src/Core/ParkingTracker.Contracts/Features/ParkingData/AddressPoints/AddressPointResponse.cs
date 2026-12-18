namespace ParkingTracker.Contracts.Features.ParkingData.AddressPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One address point, as upstream sent it: position in EPSG:3857.
/// </summary>
/// <param name="Text">The street text of the address.</param>
/// <param name="HouseNumber">The house number.</param>
/// <param name="HouseLetter">The house letter; empty for none.</param>
/// <param name="X">The X coordinate in EPSG:3857.</param>
/// <param name="Y">The Y coordinate in EPSG:3857.</param>
public sealed record AddressPointResponse(string Text, int HouseNumber, string HouseLetter, double X, double Y);
