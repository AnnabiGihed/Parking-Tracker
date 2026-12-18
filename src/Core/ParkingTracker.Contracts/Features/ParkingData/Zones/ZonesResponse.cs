using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The street surfaces inside a bounding box with the freshness of their datasets.
/// </summary>
/// <param name="Zones">The surfaces that intersect the box.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record ZonesResponse(IReadOnlyList<ZoneSurfaceResponse> Zones, IReadOnlyList<FreshnessEntryResponse> Freshness);
