namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One answer of an upstream service: the body text and the number of bytes that were read for it.
/// </summary>
/// <param name="Body">The body text.</param>
/// <param name="Bytes">The number of bytes read.</param>
public sealed record UpstreamPage(string Body, long Bytes);
