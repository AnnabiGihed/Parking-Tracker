using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Domain.Primitives;

namespace ParkingTracker.Domain.Features.CoverageAreas.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The dataset a coverage area serves for one source: which snapshot, its row count and hash (the inputs of the guard
///              and of the unchanged check), when it was last verified, and the last refresh failure. It is a child of
///              <see cref="CoverageArea"/>, which holds one per source and decides every change.
/// </summary>
public sealed class PublishedDataset : Entity<PublishedDatasetId>
{
	#region Properties
	/// <summary>
	/// Gets the source of the dataset.
	/// </summary>
	public SourceKind Source { get; private set; }

	/// <summary>
	/// Gets the identifier of the published snapshot.
	/// </summary>
	public DatasetSnapshotId SnapshotId { get; private set; } = default!;

	/// <summary>
	/// Gets the number of rows of the published snapshot.
	/// </summary>
	public int RowCount { get; private set; }

	/// <summary>
	/// Gets the hash of the canonical rows of the published snapshot.
	/// </summary>
	public ContentHash ContentHash { get; private set; } = default!;

	/// <summary>
	/// Gets when the content was last confirmed against the upstream service, in UTC; it only moves forward.
	/// </summary>
	public DateTime VerifiedAtUtc { get; private set; }

	/// <summary>
	/// Gets the failure of the last refresh that failed, or <see langword="null"/> when none ever did.
	/// </summary>
	public FailureCode? LastFailureCode { get; private set; }

	/// <summary>
	/// Gets when the last refresh failed, in UTC, or <see langword="null"/> when none ever did.
	/// </summary>
	public DateTime? LastFailedAtUtc { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedDataset"/> class for the persistence layer.
	/// </summary>
	private PublishedDataset()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedDataset"/> class.
	/// </summary>
	/// <param name="source">The source of the dataset.</param>
	private PublishedDataset(SourceKind source)
		: base(PublishedDatasetId.New())
	{
		Source = source;
	}
	#endregion

	#region Internal Methods
	/// <summary>
	/// Publishes the first dataset of a source; only <see cref="CoverageArea"/> does so.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="snapshotId">The identifier of the snapshot.</param>
	/// <param name="rowCount">The number of rows.</param>
	/// <param name="contentHash">The hash of the rows.</param>
	/// <param name="verifiedAtUtc">When the content was verified, in UTC.</param>
	/// <returns>The published dataset.</returns>
	internal static PublishedDataset Publish(SourceKind source, DatasetSnapshotId snapshotId, int rowCount, ContentHash contentHash, DateTime verifiedAtUtc)
	{
		var dataset = new PublishedDataset(source);
		dataset.Replace(snapshotId, rowCount, contentHash, verifiedAtUtc);
		return dataset;
	}

	/// <summary>
	/// Serves another snapshot of the same source.
	/// </summary>
	/// <param name="snapshotId">The identifier of the snapshot.</param>
	/// <param name="rowCount">The number of rows.</param>
	/// <param name="contentHash">The hash of the rows.</param>
	/// <param name="verifiedAtUtc">When the content was verified, in UTC.</param>
	internal void Replace(DatasetSnapshotId snapshotId, int rowCount, ContentHash contentHash, DateTime verifiedAtUtc)
	{
		SnapshotId = snapshotId;
		RowCount = rowCount;
		ContentHash = contentHash;
		VerifiedAtUtc = verifiedAtUtc;
	}

	/// <summary>
	/// Moves the verification moment forward after a refresh found the same content.
	/// </summary>
	/// <param name="verifiedAtUtc">When the content was verified, in UTC.</param>
	internal void MarkVerified(DateTime verifiedAtUtc)
	{
		VerifiedAtUtc = verifiedAtUtc;
	}

	/// <summary>
	/// Records that a refresh of the source failed.
	/// </summary>
	/// <param name="failureCode">Why the refresh failed.</param>
	/// <param name="failedAtUtc">When it failed, in UTC.</param>
	internal void RecordFailure(FailureCode failureCode, DateTime failedAtUtc)
	{
		LastFailureCode = failureCode;
		LastFailedAtUtc = failedAtUtc;
	}

	/// <summary>
	/// Evaluates the dataset against its maximum age. A dataset verified exactly the maximum age ago is still fresh; past it, it is
	/// failing when a refresh failed after the verification, and stale otherwise.
	/// </summary>
	/// <param name="nowUtc">The current moment, in UTC.</param>
	/// <param name="maximumAge">The maximum age of the source.</param>
	/// <returns>The freshness of the dataset.</returns>
	internal Freshness EvaluateAt(DateTime nowUtc, TimeSpan maximumAge)
	{
		var age = nowUtc - VerifiedAtUtc;
		if (age <= maximumAge)
		{
			return Freshness.Fresh(age);
		}

		return LastFailedAtUtc > VerifiedAtUtc ? Freshness.Failing(age, LastFailureCode!) : Freshness.Stale(age);
	}
	#endregion
}
