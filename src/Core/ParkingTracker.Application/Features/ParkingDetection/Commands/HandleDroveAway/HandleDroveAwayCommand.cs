using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks whether the user has driven away from the saved car and, when so, ends the parked state: the car, its timer
///              and its alarms are cleared and the user is told once, by a notification unless the app is on screen.
/// </summary>
/// <param name="VehicleEnteredAt">When the latest in-vehicle transition was entered.</param>
/// <param name="VehicleExitedAt">When the latest in-vehicle transition was left, or <see langword="null"/> when it was not.</param>
/// <param name="LastGoodFix">The last good fix of the phone, or <see langword="null"/> when there is none.</param>
/// <param name="LastVehicleFix">The last fix at vehicle speed, or <see langword="null"/> when there is none.</param>
/// <param name="Vehicle">Which vehicle the trip is in; it matters only while the car is shared.</param>
public sealed record HandleDroveAwayCommand(DateTimeOffset VehicleEnteredAt, DateTimeOffset? VehicleExitedAt, GpsFix? LastGoodFix, GpsFix? LastVehicleFix, VehicleKind Vehicle = VehicleKind.Unknown) : ICommand<DroveAwayOutcome>;
