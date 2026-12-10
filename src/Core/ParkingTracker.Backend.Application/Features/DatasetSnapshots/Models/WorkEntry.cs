using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One roadwork or event as the works table stores it: the item itself and the texts upstream gave for when it starts and
///              ends, which the server keeps as text and the query of works active at a moment reads.
/// </summary>
/// <param name="Item">The roadwork or event.</param>
/// <param name="StartsAt">The text upstream gave for when it starts, or <see langword="null"/>.</param>
/// <param name="EndsAt">The text upstream gave for when it ends, or <see langword="null"/>.</param>
public sealed record WorkEntry(WorkItem Item, string? StartsAt, string? EndsAt);
