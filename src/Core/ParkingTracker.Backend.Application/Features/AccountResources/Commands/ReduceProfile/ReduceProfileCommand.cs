using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ReduceProfile;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to reduce the kept payload of the profile of one account to what was not split into account resources, the vehicle
///              (ADR-0043). One command per account, so one account that fails does not stop the others.
/// </summary>
/// <param name="AccountId">The identifier of the account.</param>
public sealed record ReduceProfileCommand(Guid AccountId) : ICommand<bool>;
