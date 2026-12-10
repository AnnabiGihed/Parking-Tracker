using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Shared.ValueObjects;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The outline of one municipality as UrbIS draws it, in Web Mercator. The server keeps the 19 outlines of the region to
///              tell which municipalities a bounding box touches, so a box answer checks the freshness of exactly those areas.
/// </summary>
/// <param name="Area">The code of the municipality.</param>
/// <param name="NationalCode">The national (NIS) code UrbIS gives the municipality.</param>
/// <param name="FrenchName">The name of the municipality in French.</param>
/// <param name="DutchName">The name of the municipality in Dutch.</param>
/// <param name="Shape">The outline in Web Mercator.</param>
public sealed record AreaOutline(AreaCode Area, string NationalCode, string FrenchName, string DutchName, SurfaceShape Shape);
