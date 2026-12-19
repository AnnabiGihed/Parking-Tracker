namespace ParkingTracker.Domain.Features.Availability.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The two counters of one street segment in one 10-minute bucket (ADR-0045 section 5). It holds no account, device,
///              position or receive time: only the key, the bucket start and the counts the evaluation reads.
/// </summary>
/// <param name="SegmentKey">The key of the street segment.</param>
/// <param name="BucketStart">The start of the bucket, in UTC; a multiple of 10 minutes.</param>
/// <param name="Parked">How many accepted <see cref="ContributionKind.Parked"/> events the bucket holds.</param>
/// <param name="Left">How many accepted <see cref="ContributionKind.Left"/> events the bucket holds.</param>
public sealed record BucketCount(string SegmentKey, DateTimeOffset BucketStart, int Parked, int Left);
