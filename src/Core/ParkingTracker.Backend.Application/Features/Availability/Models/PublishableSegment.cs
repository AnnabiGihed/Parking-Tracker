namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A street segment that may be published: it is enabled and not retired. Only the key and the area are needed, so the shape is not read.
/// </summary>
/// <param name="Key">The key of the segment.</param>
/// <param name="AreaCode">The code of the area of the segment.</param>
public sealed record PublishableSegment(string Key, string AreaCode);
