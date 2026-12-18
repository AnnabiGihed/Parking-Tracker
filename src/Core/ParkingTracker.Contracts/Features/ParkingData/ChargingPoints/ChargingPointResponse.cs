namespace ParkingTracker.Contracts.Features.ParkingData.ChargingPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One charging point marker.
/// </summary>
/// <param name="Latitude">The latitude.</param>
/// <param name="Longitude">The longitude.</param>
/// <param name="Operator">The operator, or <see langword="null"/>.</param>
/// <param name="Points">The number of points as upstream wrote it, or <see langword="null"/>.</param>
/// <param name="Power">The power, or <see langword="null"/>.</param>
/// <param name="Standard">The connector standard, or <see langword="null"/>.</param>
/// <param name="Type">The type of current, or <see langword="null"/>.</param>
public sealed record ChargingPointResponse(double Latitude, double Longitude, string? Operator, string? Points, string? Power, string? Standard, string? Type);
