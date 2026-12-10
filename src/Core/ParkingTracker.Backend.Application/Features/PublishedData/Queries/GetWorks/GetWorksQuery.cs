using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetWorks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the roadworks and events inside a bounding box that are active at a moment (architecture 5.5).
/// </summary>
/// <param name="BoundingBox">The box as <c>minLon,minLat,maxLon,maxLat</c> in EPSG:4326.</param>
/// <param name="At">The moment the items must be active at, as ISO 8601 text, or <see langword="null"/> for now.</param>
public sealed record GetWorksQuery(string? BoundingBox, string? At) : IBoundingBoxQuery, IQuery<DataAnswer<WorkItem>>;
