using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.Application.Features.Shared.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The saved car and the saved timer as one read of the settings store gave them, so that both come from the same state.
/// </summary>
/// <param name="Car">The parked car, or <see langword="null"/> when none is saved.</param>
/// <param name="Timer">The timer, or <see langword="null"/> when none is saved.</param>
public readonly record struct SavedParking(ParkedCar? Car, ParkingTimer? Timer);
