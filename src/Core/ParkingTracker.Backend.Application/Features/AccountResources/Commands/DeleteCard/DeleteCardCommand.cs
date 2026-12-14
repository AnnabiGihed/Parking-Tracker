using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteCard;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to delete the card of the own account, if it is at the revision the caller read (ADR-0043).
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="ExpectedRevision">The revision the deletion is based on.</param>
public sealed record DeleteCardCommand(Guid AccountId, long ExpectedRevision) : ICommand;
