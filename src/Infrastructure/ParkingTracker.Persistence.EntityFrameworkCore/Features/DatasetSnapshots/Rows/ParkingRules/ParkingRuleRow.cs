using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ParkingRules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>parking_rules</c>: the paid-hours rule of a zone code, with the validity text upstream gave. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class ParkingRuleRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the code of the zone the rule applies to.
	/// </summary>
	public string Code { get; set; } = default!;

	/// <summary>
	/// Gets or sets the kind of zone, stored as the name of the enumeration.
	/// </summary>
	public string? ZoneType { get; set; }

	/// <summary>
	/// Gets or sets the name of the rule.
	/// </summary>
	public string? Name { get; set; }

	/// <summary>
	/// Gets or sets the days of the week on which parking is paid, as day numbers.
	/// </summary>
	public int[] PaidDays { get; set; } = default!;

	/// <summary>
	/// Gets or sets the hour paid parking starts.
	/// </summary>
	public string? StartHour { get; set; }

	/// <summary>
	/// Gets or sets the hour paid parking ends.
	/// </summary>
	public string? EndHour { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether parking is paid on public holidays.
	/// </summary>
	public bool PaidOnHolidays { get; set; }

	/// <summary>
	/// Gets or sets the charge for sixty minutes.
	/// </summary>
	public decimal? Charge60 { get; set; }

	/// <summary>
	/// Gets or sets the free minutes.
	/// </summary>
	public int? FreeTime { get; set; }

	/// <summary>
	/// Gets or sets the maximum minutes.
	/// </summary>
	public int? MaxTime { get; set; }

	/// <summary>
	/// Gets or sets the flat fee.
	/// </summary>
	public decimal? Fee { get; set; }

	/// <summary>
	/// Gets or sets the text upstream gave for when the rule becomes active.
	/// </summary>
	public string? ActiveFrom { get; set; }

	/// <summary>
	/// Gets or sets the text upstream gave for when the rule is disabled.
	/// </summary>
	public string? DisabledOn { get; set; }
	#endregion
}
