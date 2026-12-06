using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;

namespace ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The addresses suggested for a partial text.
/// </summary>
/// <param name="Matches">The suggestions, best first; empty when nothing matches.</param>
public sealed record SuggestAddressesResponse(IReadOnlyList<AddressMatch> Matches);
