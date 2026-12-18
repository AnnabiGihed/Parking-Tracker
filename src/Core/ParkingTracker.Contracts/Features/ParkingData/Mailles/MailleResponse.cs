namespace ParkingTracker.Contracts.Features.ParkingData.Mailles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One maille of a resident sector, as upstream sent it: geometry in EPSG:3857.
/// </summary>
/// <param name="ZoneCode">The zone code of the maille.</param>
/// <param name="NameFrench">The name in French, or <see langword="null"/>.</param>
/// <param name="Polygons">The maille: polygons of rings of <c>[x, y]</c> positions in EPSG:3857.</param>
public sealed record MailleResponse(string ZoneCode, string? NameFrench, IReadOnlyList<IReadOnlyList<IReadOnlyList<double[]>>> Polygons);
