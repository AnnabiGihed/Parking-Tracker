namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The availability of the areas a box touches, with the strong entity tag of that content (ADR-0045 section 7). It holds no count.
/// </summary>
/// <param name="AsOf">The boundary the state was computed at, in UTC.</param>
/// <param name="EnabledAreas">The enabled areas of the box, sorted.</param>
/// <param name="Available">The keys of the available segments of those areas, sorted.</param>
/// <param name="EntityTag">The strong tag, with its quotes, that changes with the boundary and the content.</param>
public sealed record AvailabilityAnswer(DateTimeOffset AsOf, IReadOnlyList<string> EnabledAreas, IReadOnlyList<string> Available, string EntityTag);
