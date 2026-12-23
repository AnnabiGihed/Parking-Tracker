using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Queries.GetOccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the parking spaces of a box that are shown as occupied (ADR-0054): their positions and nothing else.
/// </summary>
/// <param name="BoundingBox">The box as <c>minLon,minLat,maxLon,maxLat</c> in EPSG:4326.</param>
public sealed record GetOccupiedSpacesQuery(string? BoundingBox) : IBoundingBoxQuery, IQuery<IReadOnlyList<GeoPoint>>;
