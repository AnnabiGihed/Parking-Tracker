namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The region-wide totals of one Brussels day (ADR-0045 section 3). They hold no segment, area or account.
/// </summary>
/// <param name="Day">The Brussels day.</param>
/// <param name="EventsReceived">The events accepted for processing.</param>
/// <param name="EventsCounted">The events that raised a counter.</param>
/// <param name="SegmentsPublished">The segments published as available, added up over the boundaries of the day.</param>
public sealed record DailyTotal(DateOnly Day, int EventsReceived, int EventsCounted, int SegmentsPublished);
