namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What one rebuild of the segments did, for the log of the job.
/// </summary>
/// <param name="Produced">The segments the build produced.</param>
/// <param name="Retired">The segments whose key is no longer produced and that were marked retired.</param>
/// <param name="Deleted">The retired segments that were past their 30 days and deleted.</param>
/// <param name="AreasKept">The areas whose published surfaces produced no segment while segments were stored for them; those were kept, not retired.</param>
public sealed record SegmentRebuildCounts(int Produced, int Retired, int Deleted, IReadOnlyList<string>? AreasKept = null);
