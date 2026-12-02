using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReservedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the published reserved on-street spaces inside a bounding box (architecture 5.5), answered only while every dataset it draws from is fresh.
/// </summary>
/// <param name="BoundingBox">The box as <c>minLon,minLat,maxLon,maxLat</c> in EPSG:4326.</param>
public sealed record GetReservedSpacesQuery(string? BoundingBox) : IBoundingBoxQuery, IQuery<DataAnswer<ReservedSpace>>;
