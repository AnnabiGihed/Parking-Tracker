using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.RebuildSegments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="RebuildAvailabilitySegmentsCommand"/>: builds the segments of every municipality area that has a
///              published zones snapshot with <see cref="SegmentBuilder"/>, against the segments stored earlier so that a block that did
///              not move keeps its key, and lets the store write the result. A key no longer produced is retired and deleted
///              <see cref="RetiredRetentionDays"/> days later, so an older app can still resolve it meanwhile. An area without a published
///              zones snapshot, or whose snapshot yields no segment while segments are stored, is left as it is. Running it twice on the same snapshots changes nothing.
/// </summary>
public sealed class RebuildAvailabilitySegmentsCommandHandler : ICommandHandler<RebuildAvailabilitySegmentsCommand, SegmentRebuildCounts>
{
	#region Constants
	/// <summary>
	/// The days a retired segment is kept so that older apps still resolve its key.
	/// </summary>
	public const int RetiredRetentionDays = 30;
	#endregion

	#region Fields
	/// <summary>
	/// Reads the surfaces and the stored segments and writes the result.
	/// </summary>
	private readonly IAvailabilitySegmentStore store;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RebuildAvailabilitySegmentsCommandHandler"/> class.
	/// </summary>
	/// <param name="store">Reads the surfaces and the stored segments and writes the result.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RebuildAvailabilitySegmentsCommandHandler(IAvailabilitySegmentStore store, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(clock);
		this.store = store;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<SegmentRebuildCounts>> Handle(RebuildAvailabilitySegmentsCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var areas = await store.ReadPublishedZoneSurfacesAsync(request.AreaCode, cancellationToken).ConfigureAwait(false);
		var stored = await store.ReadSegmentsAsync(request.AreaCode, cancellationToken).ConfigureAwait(false);
		var produced = new List<AvailabilitySegment>();
		var rebuilt = new List<string>();
		var kept = new List<string>();
		foreach (var area in areas)
		{
			var earlier = stored.Where(segment => string.Equals(segment.AreaCode, area.AreaCode, StringComparison.Ordinal)).ToList();
			var built = SegmentBuilder.Build(area.AreaCode, area.Surfaces, earlier);
			if (built.Count == 0 && earlier.Exists(segment => !segment.Retired))
			{
				// A snapshot that yields nothing is more likely a broken one than a municipality without parking: keep what is stored.
				// Segments that are already retired do not count, or the area would be reported as kept every day until they are deleted.
				kept.Add(area.AreaCode);
				continue;
			}

			produced.AddRange(built);
			rebuilt.Add(area.AreaCode);
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		var counts = await store.ApplyAsync(new SegmentChanges(produced, rebuilt, today, today.AddDays(-RetiredRetentionDays)), cancellationToken).ConfigureAwait(false);
		return counts with { AreasKept = kept };
	}
	#endregion
}
