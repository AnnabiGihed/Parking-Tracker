namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The bounds of a sector in degrees (EPSG:4326), which tell the phone the sector a position can belong to.
/// </summary>
/// <param name="South">The southern latitude.</param>
/// <param name="West">The western longitude.</param>
/// <param name="North">The northern latitude.</param>
/// <param name="East">The eastern longitude.</param>
public sealed record ReferenceSectorAreaResponse(double South, double West, double North, double East);
