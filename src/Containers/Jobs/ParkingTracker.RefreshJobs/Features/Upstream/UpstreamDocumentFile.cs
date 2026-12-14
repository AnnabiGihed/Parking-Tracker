namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One document of an upstream service with its bytes kept, for the work that has to read the content and not only
///              fingerprint it (the City sector builder, ADR-0043 step 11).
/// </summary>
/// <param name="Bytes">The content of the document, at most the size limit of the upstream reads.</param>
/// <param name="Document">The fingerprint of the content and the two headers the service sent with it.</param>
public sealed record UpstreamDocumentFile(byte[] Bytes, UpstreamDocument Document);
