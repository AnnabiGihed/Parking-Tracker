using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>reference_vehicle_models</c>: a car model of a curated make with the years it was registered in and
///              how many were registered (ADR-0048). It is a plain row, written by bulk copy and read through no-tracking queries,
///              with no behaviour; the rows of a snapshot are ordered by make code, then by registrations, so a make's models
///              come back in the order the phone shows them.
/// </summary>
public sealed class VehicleModelRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the stable code of the make the model belongs to, for example <c>volkswagen</c>.
	/// </summary>
	public string MakeCode { get; set; } = default!;

	/// <summary>
	/// Gets or sets the display name of the model, without the make.
	/// </summary>
	public string Name { get; set; } = default!;

	/// <summary>
	/// Gets or sets the year of the first registration, when the register has one.
	/// </summary>
	public int? FirstYear { get; set; }

	/// <summary>
	/// Gets or sets the year of the last registration, when the register has one.
	/// </summary>
	public int? LastYear { get; set; }

	/// <summary>
	/// Gets or sets the number of cars registered with the model.
	/// </summary>
	public int Registrations { get; set; }
	#endregion
}
