namespace ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The totals of one Brussels day for the whole region: what the server received, what it counted and how many segments it published.
/// </summary>
/// <param name="Day">The day in Brussels time.</param>
/// <param name="EventsReceived">The events that were accepted for processing, counted or not.</param>
/// <param name="EventsCounted">The events that raised a counter.</param>
/// <param name="SegmentsPublished">The segments that were published as available, added up over the boundaries of the day.</param>
public sealed record AvailabilityDailyTotalResponse(DateOnly Day, int EventsReceived, int EventsCounted, int SegmentsPublished);
