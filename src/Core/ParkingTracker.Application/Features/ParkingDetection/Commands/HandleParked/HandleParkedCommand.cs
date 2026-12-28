using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Says that the user has parked at a place: the app decides the spot, saves the car there and, unless the app is on
///              screen, sends one notification with the answer and, when parking is not free, the nearest spot where the card works.
/// </summary>
/// <param name="Latitude">The latitude in degrees, -90 to 90.</param>
/// <param name="Longitude">The longitude in degrees, -180 to 180.</param>
/// <param name="AccuracyMeters">The GPS accuracy in metres, or <see langword="null"/> when the device reported none.</param>
/// <param name="LastFixBeforeLoss">The last good fix before the signal was lost while driving, or <see langword="null"/> when it was not lost; near a car park it says that the car went in (ADR-0055).</param>
/// <param name="Vehicle">Which vehicle the trip was in; it matters only while the car is shared.</param>
/// <param name="VehicleEnteredAt">When the driver got into the vehicle, or <see langword="null"/> when unknown.</param>
public sealed record HandleParkedCommand(double Latitude, double Longitude, double? AccuracyMeters, GpsFix? LastFixBeforeLoss = null, VehicleKind Vehicle = VehicleKind.Unknown, DateTimeOffset? VehicleEnteredAt = null) : ICommand<ParkedOutcome>;
