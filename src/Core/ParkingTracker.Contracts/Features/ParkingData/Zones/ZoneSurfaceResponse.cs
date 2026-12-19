namespace ParkingTracker.Contracts.Features.ParkingData.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One street surface with its zone, as upstream sent it: geometry in EPSG:3857.
/// </summary>
/// <param name="Id">The identifier upstream gave, or <see langword="null"/>.</param>
/// <param name="FrenchName">The name in French.</param>
/// <param name="DutchName">The name in Dutch.</param>
/// <param name="Municipality">The municipality the surface lies in.</param>
/// <param name="ColourCode">The colour code of the zone, or <see langword="null"/>.</param>
/// <param name="ZoneCode">The zone code, or <see langword="null"/>.</param>
/// <param name="Polygons">The surface: polygons of rings of <c>[x, y]</c> positions in EPSG:3857.</param>
/// <param name="Segment">The key of the street segment of spot availability (ADR-0045) the surface belongs to, or <see langword="null"/> when none is built yet; an older server leaves it out.</param>
public sealed record ZoneSurfaceResponse(string? Id, string FrenchName, string DutchName, string Municipality, int? ColourCode, string? ZoneCode, IReadOnlyList<IReadOnlyList<IReadOnlyList<double[]>>> Polygons, string? Segment = null);
