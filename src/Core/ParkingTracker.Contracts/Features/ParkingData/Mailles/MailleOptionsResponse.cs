using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.Mailles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The maille options of one municipality with the freshness of its mailles.
/// </summary>
/// <param name="Options">One option per zone code, ordered by code.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record MailleOptionsResponse(IReadOnlyList<MailleOptionResponse> Options, IReadOnlyList<FreshnessEntryResponse> Freshness);
