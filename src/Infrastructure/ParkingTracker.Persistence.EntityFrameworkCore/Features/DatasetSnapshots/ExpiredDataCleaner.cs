using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Deletes the snapshots and runs past their retention with four statements, each run in batches of 500 with every batch in its own transaction (architecture 5.6). A
///              superseded snapshot goes 7 days after the fetch of the snapshot that replaced it and never while a published dataset
///              serves it. The rows of a snapshot and the steps of a run go by the cascade of their keys, which the table owner runs,
///              so the jobs role needs no right on the row tables. Nothing here touches an account table.
/// </summary>
internal sealed class ExpiredDataCleaner : IExpiredDataCleaner
{
	#region Constants
	/// <summary>
	/// The most snapshots or runs one statement deletes, so that no transaction holds the locks of a large cascade for long.
	/// </summary>
	private const int BatchSize = 500;
	#endregion

	#region Fields
	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ExpiredDataCleaner"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public ExpiredDataCleaner(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Repeats a delete of at most <see cref="BatchSize"/> items, each statement in its own transaction, until a batch is not full.
	/// </summary>
	/// <param name="deleteBatch">Deletes one batch and returns the number deleted.</param>
	/// <returns>A task with the total number deleted.</returns>
	private static async Task<int> InBatchesAsync(Func<Task<int>> deleteBatch)
	{
		var total = 0;
		int deleted;
		do
		{
			deleted = await deleteBatch().ConfigureAwait(false);
			total += deleted;
		}
		while (deleted >= BatchSize);
		return total;
	}
	#endregion

	#region IExpiredDataCleaner Implementation
	/// <inheritdoc />
	public async Task<CleanupCounts> DeleteExpiredAsync(CleanupCutoffs cutoffs, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(cutoffs);
		var superseded = await InBatchesAsync(
			() => dbContext.Database.ExecuteSqlAsync( // not-user-text: SQL statement, never shown
				$"""
				DELETE FROM dataset_snapshots WHERE "Id" IN (
				  SELECT s."Id" FROM dataset_snapshots s
				  WHERE s."Status" = 'Superseded'
				    AND NOT EXISTS (SELECT 1 FROM published_datasets p WHERE p."SnapshotId" = s."Id")
				    AND EXISTS (SELECT 1 FROM dataset_snapshots n
				                WHERE n."AreaCode" = s."AreaCode" AND n."Source" = s."Source"
				                  AND n."Status" IN ('Published', 'Superseded')
				                  AND n."FetchedAtUtc" > s."FetchedAtUtc" AND n."FetchedAtUtc" < {cutoffs.SupersededReplacedBeforeUtc})
				  LIMIT {BatchSize})
				""",
				cancellationToken)).ConfigureAwait(false);
		var rejected = await InBatchesAsync(
			() => dbContext.Database.ExecuteSqlAsync( // not-user-text: SQL statement, never shown
				$"""DELETE FROM dataset_snapshots WHERE "Id" IN (SELECT "Id" FROM dataset_snapshots WHERE "Status" = 'Rejected' AND "FetchedAtUtc" < {cutoffs.RejectedBeforeUtc} LIMIT {BatchSize})""",
				cancellationToken)).ConfigureAwait(false);
		var staged = await InBatchesAsync(
			() => dbContext.Database.ExecuteSqlAsync( // not-user-text: SQL statement, never shown
				$"""DELETE FROM dataset_snapshots WHERE "Id" IN (SELECT "Id" FROM dataset_snapshots WHERE "Status" IN ('Staged', 'Validated') AND "FetchedAtUtc" < {cutoffs.StagedBeforeUtc} LIMIT {BatchSize})""",
				cancellationToken)).ConfigureAwait(false);
		var runs = await InBatchesAsync(
			() => dbContext.Database.ExecuteSqlAsync( // not-user-text: SQL statement, never shown
				$"""DELETE FROM refresh_runs WHERE "Id" IN (SELECT "Id" FROM refresh_runs WHERE "StartedAtUtc" < {cutoffs.RunsStartedBeforeUtc} AND "Status" <> 'Running' LIMIT {BatchSize})""",
				cancellationToken)).ConfigureAwait(false);
		return new CleanupCounts(superseded, rejected, staged, runs);
	}
	#endregion
}
