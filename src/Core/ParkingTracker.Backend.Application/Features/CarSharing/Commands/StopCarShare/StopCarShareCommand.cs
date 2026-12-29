using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Commands.StopCarShare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Ends the sharing of the car, from either side.
/// </summary>
/// <param name="AccountId">The account.</param>
public sealed record StopCarShareCommand(Guid AccountId) : ICommand;
