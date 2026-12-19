using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the stored street segments of spot availability (ADR-0045): it reads the published zone surfaces the rebuild
///              starts from and the segments built earlier, and writes the result of a rebuild in one transaction. A segment whose key is
///              no longer produced is marked retired, not deleted, and is deleted once it is older than the retention.
/// </summary>
public interface IAvailabilitySegmentStore
{
	#region Methods
	/// <summary>
	/// Reads the zone surfaces of the published zones snapshot of every municipality area, or of one area.
	/// </summary>
	/// <param name="areaCode">The code of the one area to read, or <see langword="null"/> for every area.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the surfaces of each area that has a published zones snapshot.</returns>
	/// <exception cref="ArgumentException"><paramref name="areaCode"/> is not a valid area code.</exception>
	Task<IReadOnlyList<AreaZoneSurfaces>> ReadPublishedZoneSurfacesAsync(string? areaCode, CancellationToken cancellationToken);

	/// <summary>
	/// Reads every stored segment, retired ones included, or those of one area.
	/// </summary>
	/// <param name="areaCode">The code of the one area to read, or <see langword="null"/> for every area.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the segments.</returns>
	Task<IReadOnlyList<AvailabilitySegment>> ReadSegmentsAsync(string? areaCode, CancellationToken cancellationToken);

	/// <summary>
	/// Tells whether any segment is stored.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with <see langword="true"/> when at least one segment, retired or not, is stored.</returns>
	Task<bool> AnySegmentAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Tells whether a key names a stored segment; a retired segment still does for the 30 days it is kept, so an older app is not refused.
	/// </summary>
	/// <param name="segmentKey">The key to look up.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with <see langword="true"/> when a segment, retired or not, has the key.</returns>
	Task<bool> ExistsAsync(string segmentKey, CancellationToken cancellationToken);

	/// <summary>
	/// Reads the key and the area of every segment that may be published: enabled and not retired.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the segments.</returns>
	Task<IReadOnlyList<PublishableSegment>> ReadPublishableAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Writes the result of a rebuild: adds or updates the produced segments and clears their retirement, retires the stored segments of the
	/// rebuilt areas that are not produced, and deletes the segments retired before the given day. The same changes written twice leave the table as it was.
	/// </summary>
	/// <param name="changes">What the rebuild produced.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task with the counts of what was produced, retired and deleted.</returns>
	Task<SegmentRebuildCounts> ApplyAsync(SegmentChanges changes, CancellationToken cancellationToken);
	#endregion
}
