using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the two sector row tables share: one sector with its identity, its optional area and, as JSON documents, its
///              document fingerprints, its street rows and its tolerance agreements. A sector is one row because the phone reads a
///              sector whole and never a street alone; the nested lists keep the order of the seed file. Rows are written by bulk copy
///              and read through no-tracking queries, with no behaviour.
/// </summary>
public abstract class SectorRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the stable identifier of the sector, for example <c>pentagone</c>.
	/// </summary>
	public string SectorId { get; set; } = default!;

	/// <summary>
	/// Gets or sets the French display name.
	/// </summary>
	public string Name { get; set; } = default!;

	/// <summary>
	/// Gets or sets the Dutch display name.
	/// </summary>
	public string NameNl { get; set; } = default!;

	/// <summary>
	/// Gets or sets the identifier of the municipality the sector belongs to, or <see langword="null"/>.
	/// </summary>
	public string? Municipality { get; set; }

	/// <summary>
	/// Gets or sets the southern bound of the sector area in degrees, or <see langword="null"/> when the sector has no area.
	/// </summary>
	public decimal? South { get; set; }

	/// <summary>
	/// Gets or sets the western bound of the sector area in degrees, or <see langword="null"/> when the sector has no area.
	/// </summary>
	public decimal? West { get; set; }

	/// <summary>
	/// Gets or sets the northern bound of the sector area in degrees, or <see langword="null"/> when the sector has no area.
	/// </summary>
	public decimal? North { get; set; }

	/// <summary>
	/// Gets or sets the eastern bound of the sector area in degrees, or <see langword="null"/> when the sector has no area.
	/// </summary>
	public decimal? East { get; set; }

	/// <summary>
	/// Gets or sets the fingerprints of the official documents the sector was built from, as a JSON array of objects.
	/// </summary>
	public string Sources { get; set; } = default!;

	/// <summary>
	/// Gets or sets the street rows of the sector as a JSON array of arrays of four or five texts.
	/// </summary>
	public string Streets { get; set; } = default!;

	/// <summary>
	/// Gets or sets the tolerance agreements of the sector as a JSON array of objects, each with its own street rows.
	/// </summary>
	public string Tolerances { get; set; } = default!;
	#endregion
}
