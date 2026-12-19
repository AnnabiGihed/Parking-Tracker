namespace ParkingTracker.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The segments listed as available in a box, with the state of the area, for the free-spot ranking and the map layer.
/// </summary>
/// <param name="State">The state of the area.</param>
/// <param name="Keys">The keys of the available segments; empty unless <paramref name="State"/> is <see cref="AvailabilityLayerState.Showing"/>.</param>
/// <param name="Lifetime">How long the answer may be kept.</param>
public sealed record AvailableSegments(AvailabilityLayerState State, IReadOnlySet<string> Keys, TimeSpan Lifetime);
