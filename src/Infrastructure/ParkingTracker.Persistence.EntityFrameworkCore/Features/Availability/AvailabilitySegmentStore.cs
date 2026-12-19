using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ZoneSurfaces;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the published zone surfaces and the stored segments, and writes the result of a rebuild (ADR-0045 section 5). Surfaces
///              are read one area at a time to hold one municipality in memory. A write is one transaction, so a failed rebuild leaves the
///              table as it was, and it keeps the enabled flag an operator set; only changed columns are written.
/// </summary>
internal sealed class AvailabilitySegmentStore : IAvailabilitySegmentStore
{
	#region Constants
	/// <summary>
	/// The key of the advisory lock that makes the writes of rebuilds follow each other.
	/// </summary>
	private const long WriteLockKey = 4_510_001;
	#endregion

	#region Fields
	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilitySegmentStore"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public AvailabilitySegmentStore(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IAvailabilitySegmentStore Implementation
	/// <inheritdoc />
	public async Task<IReadOnlyList<AreaZoneSurfaces>> ReadPublishedZoneSurfacesAsync(string? areaCode, CancellationToken cancellationToken)
	{
		var wanted = ParseArea(areaCode);
		var sources = await (
			from dataset in dbContext.Set<PublishedDataset>().AsNoTracking()
			join snapshot in dbContext.Set<DatasetSnapshot>().AsNoTracking() on dataset.SnapshotId equals snapshot.Id
			where dataset.Source == SourceKind.Zones && (wanted == null || snapshot.AreaCode == wanted)
			orderby snapshot.AreaCode
			select new { snapshot.AreaCode, SnapshotId = snapshot.Id })
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		var areas = new List<AreaZoneSurfaces>();
		foreach (var source in sources)
		{
			List<DatasetSnapshotId> snapshotIds = [source.SnapshotId];
			var rows = await dbContext.Set<ZoneSurfaceRow>().AsNoTracking()
				.Where(row => snapshotIds.Contains(row.SnapshotId))
				.OrderBy(row => row.Ordinal)
				.ToListAsync(cancellationToken)
				.ConfigureAwait(false);
			areas.Add(new AreaZoneSurfaces(
				source.AreaCode.Value,
				[.. rows.Select(row => new ZoneSurface(row.ZoneId, row.FrenchName, row.DutchName, row.Municipality, row.ColourCode, row.ZoneCode, SnapshotGeometry.ToShape(row.Shape)))]));
		}

		return areas;
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<AvailabilitySegment>> ReadSegmentsAsync(string? areaCode, CancellationToken cancellationToken)
	{
		var rows = await dbContext.Set<AvailabilitySegmentRow>().AsNoTracking().Where(row => areaCode == null || row.AreaCode == areaCode).OrderBy(row => row.Key).ToListAsync(cancellationToken).ConfigureAwait(false);
		return [.. rows.Select(row => new AvailabilitySegment(row.Key, row.AreaCode, row.FrenchStreet, row.DutchStreet, SnapshotGeometry.ToShape(row.Shape), row.RetiredOn is not null))];
	}

	/// <inheritdoc />
	public async Task<bool> ExistsAsync(string segmentKey, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrEmpty(segmentKey);
		return await dbContext.Set<AvailabilitySegmentRow>().AsNoTracking().AnyAsync(row => row.Key == segmentKey, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<PublishableSegment>> ReadPublishableAsync(CancellationToken cancellationToken)
	{
		var rows = await dbContext.Set<AvailabilitySegmentRow>().AsNoTracking()
			.Where(row => row.Enabled && row.RetiredOn == null)
			.Select(row => new { row.Key, row.AreaCode })
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return [.. rows.Select(row => new PublishableSegment(row.Key, row.AreaCode))];
	}

	/// <inheritdoc />
	public async Task<bool> AnySegmentAsync(CancellationToken cancellationToken)
	{
		return await dbContext.Set<AvailabilitySegmentRow>().AsNoTracking().AnyAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<SegmentRebuildCounts> ApplyAsync(SegmentChanges changes, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(changes);
		var strategy = dbContext.Database.CreateExecutionStrategy();
		return await strategy.ExecuteAsync(async () =>
		{
			var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				dbContext.ChangeTracker.Clear();

				// Two rebuilds that overlap would both insert the same new keys; the second waits here and then updates them.
				// The keys of the produced segments were allocated before this lock from a read taken earlier. That is safe only because the
				// recurring job is the one writer and Hangfire runs it one at a time; a second writer would need the read inside the lock.
				_ = await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({WriteLockKey})", cancellationToken).ConfigureAwait(false); // not-user-text: SQL
				await UpsertAsync(changes.Produced, cancellationToken).ConfigureAwait(false);
				var producedKeys = changes.Produced.Select(segment => segment.Key).ToArray();
				var areas = changes.RebuiltAreas.ToArray();
				var today = changes.Today;
				var retired = await dbContext.Set<AvailabilitySegmentRow>()
					.Where(row => areas.Contains(row.AreaCode) && row.RetiredOn == null && !producedKeys.Contains(row.Key))
					.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.RetiredOn, today), cancellationToken)
					.ConfigureAwait(false);
				var cutoff = changes.DeleteRetiredBefore;
				var deleted = await dbContext.Set<AvailabilitySegmentRow>()
					.Where(row => row.RetiredOn != null && row.RetiredOn < cutoff)
					.ExecuteDeleteAsync(cancellationToken)
					.ConfigureAwait(false);
				await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
				return new SegmentRebuildCounts(changes.Produced.Count, retired, deleted);
			}
		}).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the area code of a request.
	/// </summary>
	/// <param name="areaCode">The code, or <see langword="null"/> for every area.</param>
	/// <returns>The code, or <see langword="null"/> when none was asked for.</returns>
	/// <exception cref="ArgumentException"><paramref name="areaCode"/> is not a valid area code.</exception>
	private static AreaCode? ParseArea(string? areaCode)
	{
		if (areaCode is null)
		{
			return null;
		}

		var parsed = AreaCode.Create(areaCode);
		return parsed.IsSuccess ? parsed.Value : throw new ArgumentException("The area code is not valid.", nameof(areaCode)); // not-user-text: diagnostic of a programming error, never shown
	}

	/// <summary>
	/// Adds the segments that are new and updates the ones that exist, then clears the tracker.
	/// </summary>
	/// <param name="produced">The segments of the rebuild.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the rows are saved.</returns>
	private async Task UpsertAsync(IReadOnlyList<AvailabilitySegment> produced, CancellationToken cancellationToken)
	{
		var keys = produced.Select(segment => segment.Key).ToArray();
		var existing = await dbContext.Set<AvailabilitySegmentRow>().Where(row => keys.Contains(row.Key)).ToDictionaryAsync(row => row.Key, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);
		foreach (var segment in produced)
		{
			var shape = SnapshotGeometry.ToMultiPolygon(segment.Shape);
			if (existing.TryGetValue(segment.Key, out var row))
			{
				row.AreaCode = segment.AreaCode;
				row.FrenchStreet = segment.FrenchStreet;
				row.DutchStreet = segment.DutchStreet;
				row.RetiredOn = null;
				if (!row.Shape.EqualsExact(shape))
				{
					row.Shape = shape;
				}
			}
			else
			{
				_ = dbContext.Set<AvailabilitySegmentRow>().Add(new AvailabilitySegmentRow
				{
					Key = segment.Key,
					AreaCode = segment.AreaCode,
					FrenchStreet = segment.FrenchStreet,
					DutchStreet = segment.DutchStreet,
					Shape = shape,
					Enabled = true,
				});
			}
		}

		_ = await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		dbContext.ChangeTracker.Clear();
	}
	#endregion
}
