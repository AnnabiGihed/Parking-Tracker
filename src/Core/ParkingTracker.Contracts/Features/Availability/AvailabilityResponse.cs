namespace ParkingTracker.Contracts.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of <c>GET /api/v1/availability</c> (ADR-0045 section 7): which street segments of a box are available now. It holds
///              no count, no time finer than the bucket boundary, no account and no vehicle. A segment of an enabled area that is not
///              listed is not available; an area that is not enabled gives no signal, which never means full.
/// </summary>
/// <param name="AsOf">The bucket boundary the state was computed at, in UTC.</param>
/// <param name="EnabledAreas">The codes of the areas of the box where availability is published; empty while the feature is off or the region is not activated.</param>
/// <param name="Available">The keys of the available segments of those areas.</param>
public sealed record AvailabilityResponse(DateTimeOffset AsOf, IReadOnlyList<string> EnabledAreas, IReadOnlyList<string> Available);
