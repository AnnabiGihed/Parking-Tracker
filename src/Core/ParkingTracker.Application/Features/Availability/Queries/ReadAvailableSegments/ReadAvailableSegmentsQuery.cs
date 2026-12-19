using ParkingTracker.Application.Features.Availability.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Application.Features.Availability.Queries.ReadAvailableSegments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks which street segments of a box are listed as available, for the free-spot ranking and the map layer. The box is in degrees.
/// </summary>
/// <param name="South">The south edge of the box.</param>
/// <param name="West">The west edge of the box.</param>
/// <param name="North">The north edge of the box.</param>
/// <param name="East">The east edge of the box.</param>
public sealed record ReadAvailableSegmentsQuery(double South, double West, double North, double East) : IQuery<AvailableSegments>;
