using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ReservedSpaces;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The occupied spaces on PostgreSQL (ADR-0054). The staged changes are tracked for the unit of work, so a space is taken or freed in
///              the transaction of the parking session; the clean-up is one statement that takes effect at once.
/// </summary>
internal sealed class OccupiedSpaceStore : IOccupiedSpaceStore
{
	#region Fields
	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly DbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceStore"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public OccupiedSpaceStore(DbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IOccupiedSpaceStore Implementation
	/// <inheritdoc />
	public async Task<MercatorPoint?> FindPublishedSpaceAsync(GeoPoint position, CancellationToken cancellationToken)
	{
		var point = SnapshotGeometry.ToPoint(position);
		var found = await PublishedSpaces()
			.Where(space => space.Position.IsWithinDistance(point, OccupiedSpaceRules.MatchDistance))
			.OrderBy(space => space.Position.Distance(point))
			.Select(space => space.Position)
			.FirstOrDefaultAsync(cancellationToken)
			.ConfigureAwait(false);
		return found is null ? null : SnapshotGeometry.ToMercatorPoint(found);
	}

	/// <inheritdoc />
	public async Task<OccupiedSpaceClaim?> FindAsync(Guid claimId, CancellationToken cancellationToken)
	{
		var row = await dbContext.Set<OccupiedSpaceRow>().FindAsync([claimId], cancellationToken).ConfigureAwait(false);
		return row is null ? null : new OccupiedSpaceClaim(row.ClaimId, SnapshotGeometry.ToMercatorPoint(row.Position), row.ExpiresAtUtc);
	}

	/// <inheritdoc />
	public async Task StageAsync(OccupiedSpaceClaim claim, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(claim);
		var rows = dbContext.Set<OccupiedSpaceRow>();
		var row = await rows.FindAsync([claim.Id], cancellationToken).ConfigureAwait(false);
		if (row is not null)
		{
			row.ExpiresAtUtc = claim.ExpiresAt.ToUniversalTime();
			return;
		}

		_ = rows.Add(new OccupiedSpaceRow { ClaimId = claim.Id, Position = SnapshotGeometry.ToPoint(claim.Position), ExpiresAtUtc = claim.ExpiresAt.ToUniversalTime() });
	}

	/// <inheritdoc />
	public async Task StageRemovalAsync(Guid claimId, CancellationToken cancellationToken)
	{
		var rows = dbContext.Set<OccupiedSpaceRow>();
		var row = await rows.FindAsync([claimId], cancellationToken).ConfigureAwait(false);
		if (row is not null)
		{
			_ = rows.Remove(row);
		}
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<GeoPoint>> ReadAsync(GeoBox box, DateTimeOffset now, int limit, CancellationToken cancellationToken)
	{
		var rectangle = SnapshotGeometry.ToRectangle(box);
		var moment = now.ToUniversalTime();
		var published = PublishedSpaces();
		var positions = await dbContext.Set<OccupiedSpaceRow>().AsNoTracking()
			.Where(row => row.ExpiresAtUtc > moment && row.Position.Intersects(rectangle))
			.Where(row => published.Any(space => space.Position.IsWithinDistance(row.Position, OccupiedSpaceRules.MatchDistance)))
			.OrderBy(row => row.Position.X)
			.ThenBy(row => row.Position.Y)
			.Select(row => row.Position)
			.Take(limit)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);

		// Two drivers may hold the same space; a repeat would tell that, so it is shown once.
		return [.. positions.Select(SnapshotGeometry.ToGeoPoint).Distinct()];
	}

	/// <inheritdoc />
	public async Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
	{
		var moment = now.ToUniversalTime();
		return await dbContext.Set<OccupiedSpaceRow>().Where(row => row.ExpiresAtUtc <= moment).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a read of the parking spaces of the snapshots that are published now.
	/// </summary>
	/// <returns>The query.</returns>
	private IQueryable<ReservedSpaceRow> PublishedSpaces()
	{
		var published = dbContext.Set<PublishedDataset>().AsNoTracking().Where(dataset => dataset.Source == SourceKind.Spaces).Select(dataset => dataset.SnapshotId);
		return dbContext.Set<ReservedSpaceRow>().AsNoTracking().Where(space => published.Contains(space.SnapshotId));
	}
	#endregion
}
