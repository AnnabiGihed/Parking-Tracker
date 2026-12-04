using ParkingTracker.Infrastructure.Upstream.Features.Documents;

namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One document of an upstream service: what its bytes fingerprint to and the two headers the service sent with it.
/// </summary>
/// <param name="Content">The fingerprint of the bytes.</param>
/// <param name="ETag">The <c>ETag</c> header, or <see langword="null"/>.</param>
/// <param name="LastModified">The <c>Last-Modified</c> header, or <see langword="null"/>.</param>
public sealed record UpstreamDocument(DocumentContent Content, string? ETag, string? LastModified);
