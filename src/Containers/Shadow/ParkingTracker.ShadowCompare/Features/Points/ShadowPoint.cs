namespace ParkingTracker.ShadowCompare.Features.Points;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One place of the comparison: where the two engines are asked, and the sector a Bruxelles card for it would name.
/// </summary>
/// <param name="Id">The unique, stable identifier of the point; the comparison rows name it.</param>
/// <param name="Description">What the point is, for a reader of the rows.</param>
/// <param name="Latitude">The latitude in degrees.</param>
/// <param name="Longitude">The longitude in degrees.</param>
/// <param name="Sector">The sector of the point for a Bruxelles card, or <see langword="null"/> when it has none (the card then names the pentagon).</param>
public sealed record ShadowPoint(string Id, string Description, double Latitude, double Longitude, string? Sector);
