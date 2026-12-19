using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.RecordEvent;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to take in one event of spot availability (ADR-0045 sections 3 and 7): an account that consented says a car parked or left a
///              street segment. The answer is the same whether the event is counted or not, so the caller cannot tell a repeat from a count.
///              The command is never logged: it holds the account next to the segment.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="Kind">The name of the kind, <c>Parked</c> or <c>Left</c>; checked by the handler.</param>
/// <param name="Segment">The key of the segment; checked by the handler.</param>
/// <param name="AppVersion">The version of the app that sent the event, from the request header, or <see langword="null"/> when none was sent.</param>
public sealed record RecordAvailabilityEventCommand(Guid AccountId, string? Kind, string? Segment, string? AppVersion) : ICommand;
