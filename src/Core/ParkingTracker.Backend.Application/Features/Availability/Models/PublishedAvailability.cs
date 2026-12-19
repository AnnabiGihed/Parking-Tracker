namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The state published at one bucket boundary (ADR-0045 section 3): the areas where availability is shown and, per area, the
///              keys of the available segments. It holds no count. It is valid until the next boundary.
/// </summary>
/// <param name="AsOf">The boundary the state was computed at, in UTC.</param>
/// <param name="ValidUntil">The next boundary, in UTC; from then on the state is no longer served.</param>
/// <param name="AvailableByArea">The keys of the available segments by area code, sorted; an area without an available segment is listed with an empty list, and an area missing from it is not enabled.</param>
public sealed record PublishedAvailability(DateTimeOffset AsOf, DateTimeOffset ValidUntil, IReadOnlyDictionary<string, IReadOnlyList<string>> AvailableByArea);
