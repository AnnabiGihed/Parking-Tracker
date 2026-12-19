using ParkingTracker.Application.Features.Availability.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Application.Features.Availability.Queries.GetAvailableSurfaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the street surfaces of the segments listed as available in a box, for the map layer. The box is in degrees.
/// </summary>
/// <param name="South">The south edge of the box.</param>
/// <param name="West">The west edge of the box.</param>
/// <param name="North">The north edge of the box.</param>
/// <param name="East">The east edge of the box.</param>
public sealed record GetAvailableSurfacesQuery(double South, double West, double North, double East) : IQuery<AvailableSurfaces>;
