using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the published street surfaces inside a bounding box (architecture 5.5), answered only while every dataset it draws from is fresh.
/// </summary>
/// <param name="BoundingBox">The box as <c>minLon,minLat,maxLon,maxLat</c> in EPSG:4326.</param>
public sealed record GetZonesQuery(string? BoundingBox) : IBoundingBoxQuery, IQuery<DataAnswer<ZoneSurface>>;
