namespace ParkingTracker.Contracts.Features.ParkingData.CarParks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One car park marker.
/// </summary>
/// <param name="Latitude">The latitude.</param>
/// <param name="Longitude">The longitude.</param>
/// <param name="Name">The name, or <see langword="null"/>.</param>
/// <param name="Address">The address.</param>
/// <param name="Capacity">The capacity as upstream wrote it, or <see langword="null"/>.</param>
/// <param name="DisabledCapacity">The places for people with reduced mobility, or <see langword="null"/>.</param>
/// <param name="Operator">The operator, or <see langword="null"/>.</param>
/// <param name="Phone">The phone number, or <see langword="null"/>.</param>
/// <param name="MaxHeight">The maximum height, or <see langword="null"/>.</param>
public sealed record CarParkResponse(double Latitude, double Longitude, string? Name, string Address, string? Capacity, string? DisabledCapacity, string? Operator, string? Phone, string? MaxHeight);
