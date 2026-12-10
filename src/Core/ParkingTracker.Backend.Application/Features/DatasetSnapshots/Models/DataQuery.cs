using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What a read of published parking data asks for: the rows of one area, of the listed areas, or of every area, optionally only those that
///              intersect a bounding box. The box is in EPSG:4326 like the bounding box of the API and of the upstream requests; the
///              reader converts it to the EPSG:3857 of the stored geometry.
/// </summary>
/// <param name="Area">The area to read, or <see langword="null"/> for every area.</param>
/// <param name="Box">The bounding box in EPSG:4326, or <see langword="null"/> for every row; ignored by sources whose rows have no geometry.</param>
/// <param name="RowLimit">The most rows to return, or <see langword="null"/> for no limit; the reader reads one more to tell whether the limit was exceeded.</param>
/// <param name="Areas">The areas to read, or <see langword="null"/> for the area of <paramref name="Area"/> or every area; an empty list reads no area.</param>
public sealed record DataQuery(AreaCode? Area = null, GeoBox? Box = null, int? RowLimit = null, IReadOnlyList<AreaCode>? Areas = null);
