namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>availability_daily_totals</c> (ADR-0045 section 3): the region-wide totals of one Brussels day for the admin app.
///              It holds no segment, area or account, and is kept 30 days. A plain row with no behaviour; the totals are raised by the database.
/// </summary>
public sealed class AvailabilityDailyTotalRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the Brussels day, the primary key.
	/// </summary>
	public DateOnly Day { get; set; }

	/// <summary>
	/// Gets or sets the events accepted for processing that day, counted or not.
	/// </summary>
	public int EventsReceived { get; set; }

	/// <summary>
	/// Gets or sets the events that raised a counter that day.
	/// </summary>
	public int EventsCounted { get; set; }

	/// <summary>
	/// Gets or sets the segments published as available, added up over the boundaries of the day.
	/// </summary>
	public int SegmentsPublished { get; set; }
	#endregion
}
