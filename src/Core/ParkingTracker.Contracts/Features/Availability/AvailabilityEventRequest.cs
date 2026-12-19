namespace ParkingTracker.Contracts.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The body of <c>POST /api/v1/availability/events</c> (ADR-0045 section 7): one thing a driver who consented shares, and where.
///              It holds no position, time, plate, vehicle, session or device: the server takes the time from the moment it receives it.
/// </summary>
/// <param name="Kind">What happened: <c>Parked</c> or <c>Left</c>.</param>
/// <param name="Segment">The key of the street segment, as <c>GET /api/v1/zones</c> gives it on each surface.</param>
public sealed record AvailabilityEventRequest(string? Kind, string? Segment);
