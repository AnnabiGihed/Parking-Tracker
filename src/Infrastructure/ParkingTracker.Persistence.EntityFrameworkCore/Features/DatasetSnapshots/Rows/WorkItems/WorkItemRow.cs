using NetTopologySuite.Geometries;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.WorkItems;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>works</c>: a roadwork or an event, with the validity text upstream gave. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class WorkItemRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the points or the surface of the work, in EPSG:3857.
	/// </summary>
	public Geometry Shape { get; set; } = default!;

	/// <summary>
	/// Gets or sets whether the row is a roadwork or an event, stored as text.
	/// </summary>
	public WorkKind Kind { get; set; }

	/// <summary>
	/// Gets or sets the title of the work.
	/// </summary>
	public string Title { get; set; } = default!;

	/// <summary>
	/// Gets or sets where the work is.
	/// </summary>
	public string Place { get; set; } = default!;

	/// <summary>
	/// Gets or sets the text upstream gave for where the work leads to.
	/// </summary>
	public string? ToText { get; set; }

	/// <summary>
	/// Gets or sets the text upstream gave for where the work starts.
	/// </summary>
	public string? FromText { get; set; }

	/// <summary>
	/// Gets or sets who performs the work.
	/// </summary>
	public string PerformedBy { get; set; } = default!;

	/// <summary>
	/// Gets or sets the link to the page of the work.
	/// </summary>
	public string Link { get; set; } = default!;

	/// <summary>
	/// Gets or sets the text upstream gave for when the work starts.
	/// </summary>
	public string? StartsAt { get; set; }

	/// <summary>
	/// Gets or sets the text upstream gave for when the work ends.
	/// </summary>
	public string? EndsAt { get; set; }
	#endregion
}
