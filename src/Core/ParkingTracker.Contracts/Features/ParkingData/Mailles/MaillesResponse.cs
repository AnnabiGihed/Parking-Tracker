using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.Mailles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The mailles inside a bounding box with the freshness of their datasets.
/// </summary>
/// <param name="Mailles">The mailles that intersect the box.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record MaillesResponse(IReadOnlyList<MailleResponse> Mailles, IReadOnlyList<FreshnessEntryResponse> Freshness);
