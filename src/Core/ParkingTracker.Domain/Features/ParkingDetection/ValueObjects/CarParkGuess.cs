namespace ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The guess of <see cref="Services.CarParkRule"/> that the car was driven into a car park: where the signal was lost, which is
///              the best known place of the car, and the car park when only one can be meant.
/// </summary>
/// <param name="Place">The last good fix before the signal was lost.</param>
/// <param name="Name">The name of the car park, or <see langword="null"/> when it has none or a second one is about as near.</param>
public sealed record CarParkGuess(GpsFix Place, string? Name);
