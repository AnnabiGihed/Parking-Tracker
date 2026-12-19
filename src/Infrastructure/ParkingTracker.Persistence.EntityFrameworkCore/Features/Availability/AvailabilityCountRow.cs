namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>availability_counts</c> (ADR-0045 section 5): the two counters of a street segment in a 10-minute bucket. It
///              holds no account, device, position or receive time, and the table is never joined to one that does. A plain row with no
///              behaviour; the counters are raised by the database, not by this type.
/// </summary>
public sealed class AvailabilityCountRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the key of the street segment; the first part of the primary key.
	/// </summary>
	public string SegmentKey { get; set; } = default!;

	/// <summary>
	/// Gets or sets the start of the bucket, in UTC; the second part of the primary key.
	/// </summary>
	public DateTimeOffset BucketStart { get; set; }

	/// <summary>
	/// Gets or sets how many accepted <c>Parked</c> events the bucket holds.
	/// </summary>
	public int Parked { get; set; }

	/// <summary>
	/// Gets or sets how many accepted <c>Left</c> events the bucket holds.
	/// </summary>
	public int Left { get; set; }
	#endregion
}
