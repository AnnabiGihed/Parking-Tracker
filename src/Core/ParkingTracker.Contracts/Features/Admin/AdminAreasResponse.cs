namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of the admin overview: every coverage area.
/// </summary>
/// <param name="Areas">The areas, ordered by code.</param>
public sealed record AdminAreasResponse(IReadOnlyList<AdminAreaResponse> Areas);
