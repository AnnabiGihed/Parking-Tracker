namespace ParkingTracker.Contracts.Features.Health;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The status of one source of one area in <see cref="DataHealthAreaResponse"/>.
/// </summary>
/// <param name="Source">The source, for example <c>Zones</c> or <c>Rules</c>.</param>
/// <param name="Status">Fresh, Stale, Failing or Missing.</param>
public sealed record DataHealthSourceResponse(string Source, string Status);
