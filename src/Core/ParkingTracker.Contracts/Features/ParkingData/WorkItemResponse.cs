namespace ParkingTracker.Contracts.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One roadwork or event.
/// </summary>
/// <param name="Kind">Works or Event.</param>
/// <param name="Points">The positions of a point item, or <see langword="null"/> for a surface.</param>
/// <param name="Polygons">The surface of a surface item in EPSG:3857, or <see langword="null"/> for points.</param>
/// <param name="Title">The title.</param>
/// <param name="Where">Where it takes place.</param>
/// <param name="To">Until when, as upstream wrote it, or <see langword="null"/>.</param>
/// <param name="From">From when, as upstream wrote it, or <see langword="null"/>.</param>
/// <param name="By">Who carries it out; empty for unknown.</param>
/// <param name="Link">A link to more information; empty for none.</param>
public sealed record WorkItemResponse(string Kind, IReadOnlyList<PointResponse>? Points, IReadOnlyList<IReadOnlyList<IReadOnlyList<double[]>>>? Polygons, string Title, string Where, string? To, string? From, string By, string Link);
