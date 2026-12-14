using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SplitProfile;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to split the profile of one account into the account resources (ADR-0043). It is idempotent, and one command per
///              account, so one account that fails does not stop the others.
/// </summary>
/// <param name="AccountId">The identifier of the account.</param>
public sealed record SplitProfileCommand(Guid AccountId) : ICommand<bool>;
