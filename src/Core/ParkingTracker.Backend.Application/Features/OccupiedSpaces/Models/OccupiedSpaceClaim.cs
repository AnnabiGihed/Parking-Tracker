using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One space that is shown as occupied (ADR-0054). It names no account: only the encrypted parking session of the driver holds the
///              identifier of the claim.
/// </summary>
/// <param name="Id">The random identifier of the claim.</param>
/// <param name="Position">The published position of the space.</param>
/// <param name="ExpiresAt">When the space stops being shown without news of the car, in UTC.</param>
public sealed record OccupiedSpaceClaim(Guid Id, MercatorPoint Position, DateTimeOffset ExpiresAt);
