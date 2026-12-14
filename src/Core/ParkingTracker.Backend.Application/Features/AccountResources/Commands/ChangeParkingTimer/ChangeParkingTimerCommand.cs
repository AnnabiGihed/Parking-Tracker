using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangeParkingTimer;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to start, replace or stop the timer of the own parking session (ADR-0043), if the caller read the revision it names.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="ExpectedRevision">The revision of the parking session the change is based on.</param>
/// <param name="Timer">The new timer, validated before it is stored, or <see langword="null"/> to stop the timer.</param>
public sealed record ChangeParkingTimerCommand(Guid AccountId, long ExpectedRevision, TimerDocument? Timer) : ICommand<ResourceRevision>;
