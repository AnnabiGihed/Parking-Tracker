namespace ParkingTracker.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the server said about the street segments of a box (ADR-0045 section 7), with how long the phone may keep the answer.
///              It holds no count and no time finer than the bucket boundary.
/// </summary>
/// <param name="AsOf">The bucket boundary the state was computed at.</param>
/// <param name="EnabledAreas">The areas of the box where availability is published; empty when the feature is off or too few drivers take part.</param>
/// <param name="Available">The keys of the available segments of those areas.</param>
/// <param name="Lifetime">How long the answer may be kept, from the <c>max-age</c> of the server.</param>
public sealed record AvailabilityRead(DateTimeOffset AsOf, IReadOnlyList<string> EnabledAreas, IReadOnlyList<string> Available, TimeSpan Lifetime);
