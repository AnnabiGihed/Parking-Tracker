namespace ParkingTracker.Contracts.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A position in EPSG:4326.
/// </summary>
/// <param name="Latitude">The latitude.</param>
/// <param name="Longitude">The longitude.</param>
public sealed record PointResponse(double Latitude, double Longitude);
