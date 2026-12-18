using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.ChargingPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The charging points inside a bounding box; map markers only, never used for a verdict.
/// </summary>
/// <param name="ChargingPoints">The charging points inside the box.</param>
/// <param name="AsOf">When the oldest dataset used was last verified.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record ChargingPointsResponse(IReadOnlyList<ChargingPointResponse> ChargingPoints, DateTimeOffset AsOf, IReadOnlyList<FreshnessEntryResponse> Freshness);
