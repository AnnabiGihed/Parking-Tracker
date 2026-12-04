namespace ParkingTracker.Contracts.Features.Health;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of <c>GET /health/data</c>: whether every required dataset of every coverage area is Fresh, and the
///              status of each, without the moments they were verified at.
/// </summary>
/// <param name="Status">Healthy when every required dataset of every area is Fresh, Degraded otherwise; Degraded also when no area exists.</param>
/// <param name="Areas">The areas, ordered by code, each with the status of its required sources.</param>
public sealed record DataHealthResponse(string Status, IReadOnlyList<DataHealthAreaResponse> Areas);
