using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The zone surfaces of the published zones snapshot of one municipality area, which the segment rebuild turns into blocks.
/// </summary>
/// <param name="AreaCode">The code of the municipality area.</param>
/// <param name="Surfaces">The published surfaces of the area.</param>
public sealed record AreaZoneSurfaces(string AreaCode, IReadOnlyList<ZoneSurface> Surfaces);
