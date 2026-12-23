namespace ParkingTracker.Contracts.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One parking space that is occupied (ADR-0054): where it is, and nothing about the car, the driver or the time.
/// </summary>
/// <param name="Latitude">The latitude in degrees.</param>
/// <param name="Longitude">The longitude in degrees.</param>
public sealed record OccupiedSpaceResponse(double Latitude, double Longitude);
