using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to delete the parking session of the own account, if it is at the revision the caller read (ADR-0043).
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="ExpectedRevision">The revision the deletion is based on.</param>
public sealed record DeleteParkingSessionCommand(Guid AccountId, long ExpectedRevision) : ICommand;
