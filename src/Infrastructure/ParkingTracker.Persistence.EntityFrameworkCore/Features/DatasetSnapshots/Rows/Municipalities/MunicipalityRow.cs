using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Municipalities;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>reference_municipalities</c>: a municipality of the region and how its residents' card works. It is a plain row,
///              written by bulk copy and read through no-tracking queries, with no behaviour; its key is the snapshot and the position
///              of the row in it.
/// </summary>
public sealed class MunicipalityRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the stable identifier of the municipality, for example <c>saint-gilles</c>.
	/// </summary>
	public string MunicipalityId { get; set; } = default!;

	/// <summary>
	/// Gets or sets the French display name.
	/// </summary>
	public string Name { get; set; } = default!;

	/// <summary>
	/// Gets or sets the Dutch display name.
	/// </summary>
	public string NameNl { get; set; } = default!;

	/// <summary>
	/// Gets or sets the municipality name exactly as parking.brussels writes it.
	/// </summary>
	public string Mu { get; set; } = default!;

	/// <summary>
	/// Gets or sets the name of the municipality kind (how the residents' card works).
	/// </summary>
	public string Kind { get; set; } = default!;

	/// <summary>
	/// Gets or sets the zone-code prefixes of the mailles as a JSON array of texts.
	/// </summary>
	public string Prefixes { get; set; } = default!;

	/// <summary>
	/// Gets or sets the codes of the tolerance agreements as a JSON array of texts.
	/// </summary>
	public string Lims { get; set; } = default!;

	/// <summary>
	/// Gets or sets the key of the explanation shown when the card cannot be checked automatically, or <see langword="null"/>.
	/// </summary>
	public string? NoteKey { get; set; }
	#endregion
}
