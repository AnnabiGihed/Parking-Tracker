using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to store the parking session of the own account, encrypted, under a condition on what is stored (ADR-0043).
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="Session">The parking session, validated before it is stored.</param>
/// <param name="Condition">Create the session, or replace one named revision.</param>
public sealed record SaveParkingSessionCommand(Guid AccountId, ParkingSessionDocument Session, ResourceWriteCondition Condition) : ICommand<ResourceRevision>;
