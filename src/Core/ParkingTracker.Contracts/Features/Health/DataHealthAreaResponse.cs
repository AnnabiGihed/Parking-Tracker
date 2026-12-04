namespace ParkingTracker.Contracts.Features.Health;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The status of the required sources of one coverage area in <see cref="DataHealthResponse"/>.
/// </summary>
/// <param name="AreaCode">The code of the coverage area.</param>
/// <param name="Sources">The sources with their status.</param>
public sealed record DataHealthAreaResponse(string AreaCode, IReadOnlyList<DataHealthSourceResponse> Sources);
