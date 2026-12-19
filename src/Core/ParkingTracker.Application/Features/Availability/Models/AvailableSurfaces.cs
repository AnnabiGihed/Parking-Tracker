using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The street surfaces of the available segments in a box, ready to draw, with the state of the area.
/// </summary>
/// <param name="State">The state of the area.</param>
/// <param name="Surfaces">The surfaces of the available segments; empty unless <paramref name="State"/> is <see cref="AvailabilityLayerState.Showing"/>.</param>
/// <param name="Lifetime">How long the answer may be kept.</param>
public sealed record AvailableSurfaces(AvailabilityLayerState State, IReadOnlyList<ZoneSurface> Surfaces, TimeSpan Lifetime);
