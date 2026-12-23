using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Application.Features.OccupiedSpaces.Queries.ReadOccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks which parking spaces of a box are known to be occupied, for the red points on the map (ADR-0054). The box is in degrees.
/// </summary>
/// <param name="South">The south edge of the box.</param>
/// <param name="West">The west edge of the box.</param>
/// <param name="North">The north edge of the box.</param>
/// <param name="East">The east edge of the box.</param>
public sealed record ReadOccupiedSpacesQuery(double South, double West, double North, double East) : IQuery<IReadOnlyList<GeoPoint>>;
