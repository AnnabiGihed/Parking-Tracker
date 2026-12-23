namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>city_document_uploads</c>: a document the admin's phone delivered and the jobs host has not used yet
///              (ADR-0053).
/// </summary>
internal sealed class CityDocumentUploadRow
{
	#region Properties
	/// <summary>
	/// Gets the address of the document, the key of the row.
	/// </summary>
	public required string Url { get; init; }

	/// <summary>
	/// Gets or sets the bytes of the document.
	/// </summary>
	public required byte[] Content { get; set; }

	/// <summary>
	/// Gets or sets the <c>ETag</c> the City sent the phone.
	/// </summary>
	public string? ETag { get; set; }

	/// <summary>
	/// Gets or sets the <c>Last-Modified</c> the City sent the phone.
	/// </summary>
	public string? LastModified { get; set; }

	/// <summary>
	/// Gets or sets the SHA-256 of the bytes.
	/// </summary>
	public required string Sha256 { get; set; }

	/// <summary>
	/// Gets or sets when the document was received, in UTC.
	/// </summary>
	public required DateTimeOffset ReceivedAtUtc { get; set; }
	#endregion
}
