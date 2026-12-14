using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.RecordMaintenanceFailure;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to record that the maintenance pass failed to split or reduce the profile of an account today (ADR-0043), so the next
///              lists of the day leave it out and the profiles behind it get their turn.
/// </summary>
/// <param name="AccountId">The identifier of the account.</param>
public sealed record RecordMaintenanceFailureCommand(Guid AccountId) : ICommand;
