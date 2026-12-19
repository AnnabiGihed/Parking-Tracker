using NetTopologySuite.Geometries;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>availability_segments</c> (ADR-0045 section 5): a street segment of spot availability with its stable key,
///              rebuilt by a job after each zones snapshot. It is a plain row with no behaviour. A key the rebuild no longer produces gets a
///              retirement day and is kept 30 days, so an older app still resolves it.
/// </summary>
public sealed class AvailabilitySegmentRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the stable key of the segment, the primary key.
	/// </summary>
	public string Key { get; set; } = default!;

	/// <summary>
	/// Gets or sets the code of the municipality area the street was published for.
	/// </summary>
	public string AreaCode { get; set; } = default!;

	/// <summary>
	/// Gets or sets the street name in French; empty when upstream gave none.
	/// </summary>
	public string FrenchStreet { get; set; } = default!;

	/// <summary>
	/// Gets or sets the street name in Dutch; empty when upstream gave none.
	/// </summary>
	public string DutchStreet { get; set; } = default!;

	/// <summary>
	/// Gets or sets the polygons of the surfaces of the block, in EPSG:3857.
	/// </summary>
	public MultiPolygon Shape { get; set; } = default!;

	/// <summary>
	/// Gets or sets a value indicating whether availability is switched on for the segment; a new row is enabled, and a rebuild never changes the flag of an existing one.
	/// </summary>
	public bool Enabled { get; set; }

	/// <summary>
	/// Gets or sets the day (UTC) the key stopped being produced, or <see langword="null"/> while it is produced.
	/// </summary>
	public DateOnly? RetiredOn { get; set; }
	#endregion
}
