namespace ParkingTracker.Infrastructure.Upstream.Features.Documents;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What reading a document once tells: whether it is a PDF, its SHA-256 and its size.
/// </summary>
/// <param name="IsPdf">Whether the content starts with the PDF signature <c>%PDF</c>.</param>
/// <param name="Sha256">The SHA-256 of the content in lower-case hexadecimal.</param>
/// <param name="Length">The size of the content in bytes.</param>
public sealed record DocumentContent(bool IsPdf, string Sha256, long Length);
