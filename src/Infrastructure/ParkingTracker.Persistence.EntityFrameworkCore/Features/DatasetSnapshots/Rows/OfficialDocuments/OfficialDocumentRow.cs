using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.OfficialDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>official_documents</c>: the fingerprint of an official City document. It is a plain row, written by bulk copy and read through
///              no-tracking queries, with no behaviour; its key is the snapshot and the position of the row in it.
/// </summary>
public sealed class OfficialDocumentRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets or sets the address of the document.
	/// </summary>
	public string Url { get; set; } = default!;

	/// <summary>
	/// Gets or sets the entity tag the server sent.
	/// </summary>
	public string? ETag { get; set; }

	/// <summary>
	/// Gets or sets the size of the document in bytes.
	/// </summary>
	public long Length { get; set; }

	/// <summary>
	/// Gets or sets the last modification date the server sent.
	/// </summary>
	public string? LastModified { get; set; }

	/// <summary>
	/// Gets or sets the SHA-256 of the document in lower-case hexadecimal.
	/// </summary>
	public string Sha256 { get; set; } = default!;
	#endregion
}
