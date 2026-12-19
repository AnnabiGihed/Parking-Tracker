using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks which street segments of a bounding box are available now (ADR-0045 section 7). The box follows the rules and the cap of the zones.
/// </summary>
/// <param name="BoundingBox">The box as <c>minLon,minLat,maxLon,maxLat</c> in EPSG:4326.</param>
public sealed record GetAvailabilityQuery(string? BoundingBox) : IBoundingBoxQuery, IQuery<AvailabilityAnswer>;
