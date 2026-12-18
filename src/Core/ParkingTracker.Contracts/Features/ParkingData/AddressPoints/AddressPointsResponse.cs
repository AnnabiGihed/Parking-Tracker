using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.AddressPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The address points inside a bounding box with the freshness of their datasets.
/// </summary>
/// <param name="AddressPoints">The points inside the box.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record AddressPointsResponse(IReadOnlyList<AddressPointResponse> AddressPoints, IReadOnlyList<FreshnessEntryResponse> Freshness);
