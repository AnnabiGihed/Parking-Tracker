using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.CarParks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The car parks inside a bounding box; map markers only, never used for a verdict.
/// </summary>
/// <param name="CarParks">The car parks inside the box.</param>
/// <param name="AsOf">When the oldest dataset used was last verified.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record CarParksResponse(IReadOnlyList<CarParkResponse> CarParks, DateTimeOffset AsOf, IReadOnlyList<FreshnessEntryResponse> Freshness);
