using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.Publish;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to compute and publish the availability of the street segments at the current bucket boundary (ADR-0045 section 3), from
///              the last three closed buckets. The answer is the number of segments published as available. It is sent at each boundary and
///              once at start-up.
/// </summary>
public sealed record PublishAvailabilityCommand : ICommand<int>;
