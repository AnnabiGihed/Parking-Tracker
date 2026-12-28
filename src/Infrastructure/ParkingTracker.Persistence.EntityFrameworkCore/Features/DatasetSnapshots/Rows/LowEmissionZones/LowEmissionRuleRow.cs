using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.LowEmissionZones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>reference_lez_rules</c>: until when one fuel group and standard step may drive in the Brussels low-emission
///              zone. It is a plain row, written by bulk copy and read through no-tracking queries, with no behaviour.
/// </summary>
public sealed class LowEmissionRuleRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the name of the fuel group.
	/// </summary>
	public string FuelGroup { get; set; } = default!;

	/// <summary>
	/// Gets or sets the name of the standard step.
	/// </summary>
	public string Step { get; set; } = default!;

	/// <summary>
	/// Gets or sets a value indicating whether the step is allowed at all.
	/// </summary>
	public bool Allowed { get; set; }

	/// <summary>
	/// Gets or sets the last day the step is allowed, or <see langword="null"/> when no end is set.
	/// </summary>
	public DateOnly? LastAllowedDay { get; set; }

	/// <summary>
	/// Gets or sets the day the rules were read from the official site.
	/// </summary>
	public DateOnly RulesReadOn { get; set; }
	#endregion
}
