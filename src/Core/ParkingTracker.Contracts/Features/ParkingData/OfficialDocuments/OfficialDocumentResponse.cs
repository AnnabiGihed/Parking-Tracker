namespace ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The fingerprint of one official City document as it was last checked.
/// </summary>
/// <param name="Url">The address of the document.</param>
/// <param name="ETag">The entity tag the City sent, or <see langword="null"/>.</param>
/// <param name="Length">The size in bytes.</param>
/// <param name="LastModified">The last-modified date the City sent, or <see langword="null"/>.</param>
/// <param name="Sha256">The SHA-256 of the content, in hexadecimal.</param>
public sealed record OfficialDocumentResponse(string Url, string? ETag, long Length, string? LastModified, string Sha256);
