using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.Works;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The roadworks and events active at a moment inside a bounding box with the freshness of their dataset.
/// </summary>
/// <param name="Works">The items active at the moment that intersect the box.</param>
/// <param name="At">The moment the items are active at, in Brussels time.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record WorksResponse(IReadOnlyList<WorkItemResponse> Works, DateTimeOffset At, IReadOnlyList<FreshnessEntryResponse> Freshness);
