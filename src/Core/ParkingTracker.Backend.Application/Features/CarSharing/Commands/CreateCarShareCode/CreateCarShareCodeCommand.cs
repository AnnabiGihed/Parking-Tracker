using ParkingTracker.Contracts.Features.CarSharing;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Commands.CreateCarShareCode;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for a new code to share the account's car.
/// </summary>
/// <param name="AccountId">The account.</param>
public sealed record CreateCarShareCodeCommand(Guid AccountId) : ICommand<CarShareCodeResponse>;
