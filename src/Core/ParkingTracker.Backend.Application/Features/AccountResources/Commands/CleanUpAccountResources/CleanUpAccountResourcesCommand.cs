using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the daily clean-up of the account resources (ADR-0043): a parking session that nobody wrote for 30 days is deleted, so a forgotten car leaves no position; and
///              expired codes of shared cars are deleted (ADR-0058).
/// </summary>
public sealed record CleanUpAccountResourcesCommand : ICommand<CleanUpAccountResourcesResponse>;
