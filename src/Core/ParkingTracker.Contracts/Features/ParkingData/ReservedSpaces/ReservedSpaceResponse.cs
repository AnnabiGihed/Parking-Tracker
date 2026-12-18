namespace ParkingTracker.Contracts.Features.ParkingData.ReservedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One on-street space with its reservation type.
/// </summary>
/// <param name="Latitude">The latitude in EPSG:4326.</param>
/// <param name="Longitude">The longitude in EPSG:4326.</param>
/// <param name="ReservationType">The reservation type code upstream gave; 0 is not reserved.</param>
public sealed record ReservedSpaceResponse(double Latitude, double Longitude, int ReservationType);
