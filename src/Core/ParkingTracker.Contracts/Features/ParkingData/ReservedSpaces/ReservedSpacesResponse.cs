using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.ReservedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The on-street spaces inside a bounding box with the freshness of their dataset.
/// </summary>
/// <param name="Spaces">The spaces inside the box.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record ReservedSpacesResponse(IReadOnlyList<ReservedSpaceResponse> Spaces, IReadOnlyList<FreshnessEntryResponse> Freshness);
