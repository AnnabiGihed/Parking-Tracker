using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Models;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The occupied spaces (ADR-0054). The staged changes commit with the unit of work, in the transaction of the parking session they
///              belong to. No method takes or returns an account.
/// </summary>
public interface IOccupiedSpaceStore
{
	#region Methods
	/// <summary>
	/// Finds the published parking space at a position.
	/// </summary>
	/// <param name="position">The position the driver confirmed.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The position of the nearest published space within <c>OccupiedSpaceRules.MatchDistance</c>, or <see langword="null"/> when there is none.</returns>
	Task<MercatorPoint?> FindPublishedSpaceAsync(GeoPoint position, CancellationToken cancellationToken);

	/// <summary>
	/// Finds a claim.
	/// </summary>
	/// <param name="claimId">The identifier of the claim.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The claim, or <see langword="null"/> when it was freed or deleted.</returns>
	Task<OccupiedSpaceClaim?> FindAsync(Guid claimId, CancellationToken cancellationToken);

	/// <summary>
	/// Stages a claim: a new one, or a new end for the one with the same identifier.
	/// </summary>
	/// <param name="claim">The claim.</param>
	/// <param name="cancellationToken">Cancels the read of the stored claim.</param>
	/// <returns>A task that completes when the claim is staged.</returns>
	Task StageAsync(OccupiedSpaceClaim claim, CancellationToken cancellationToken);

	/// <summary>
	/// Stages the removal of a claim; one that is gone already changes nothing.
	/// </summary>
	/// <param name="claimId">The identifier of the claim.</param>
	/// <param name="cancellationToken">Cancels the read of the stored claim.</param>
	/// <returns>A task that completes when the removal is staged.</returns>
	Task StageRemovalAsync(Guid claimId, CancellationToken cancellationToken);

	/// <summary>
	/// Reads the occupied spaces of a box that are still published as parking spaces.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <param name="now">The current moment; a claim that ended by then is not read.</param>
	/// <param name="limit">The most positions to read.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The distinct positions, ordered by place so that the order tells nothing about when they were taken.</returns>
	Task<IReadOnlyList<GeoPoint>> ReadAsync(GeoBox box, DateTimeOffset now, int limit, CancellationToken cancellationToken);

	/// <summary>
	/// Deletes the claims that ended, at once and outside the unit of work.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <param name="cancellationToken">Cancels the deletion.</param>
	/// <returns>How many claims were deleted.</returns>
	Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
	#endregion
}
