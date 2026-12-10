using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Domain.Primitives;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One staged copy of the rows of a source for a coverage area, and where it is in its life (staged, validated,
///              published or rejected, superseded). The rows themselves are immutable facts keyed by the snapshot ID, outside the
///              aggregate. Only the coverage area decides publication; the snapshot records the decision. It raises no domain
///              event.
/// </summary>
public sealed class DatasetSnapshot : LightweightAggregateRoot<DatasetSnapshotId>
{
	#region Properties
	/// <summary>
	/// Gets the code of the area the rows belong to.
	/// </summary>
	public AreaCode AreaCode { get; private set; } = default!;

	/// <summary>
	/// Gets the source of the rows.
	/// </summary>
	public SourceKind Source { get; private set; }

	/// <summary>
	/// Gets when the rows were fetched, in UTC.
	/// </summary>
	public DateTime FetchedAtUtc { get; private set; }

	/// <summary>
	/// Gets the hash of the canonical rows.
	/// </summary>
	public ContentHash ContentHash { get; private set; } = default!;

	/// <summary>
	/// Gets the number of rows.
	/// </summary>
	public int RowCount { get; private set; }

	/// <summary>
	/// Gets the status of the snapshot.
	/// </summary>
	public SnapshotStatus Status { get; private set; }

	/// <summary>
	/// Gets why the snapshot was rejected, or <see langword="null"/> when it never was.
	/// </summary>
	public FailureCode? RejectionCode { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DatasetSnapshot"/> class for the persistence layer.
	/// </summary>
	private DatasetSnapshot()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DatasetSnapshot"/> class.
	/// </summary>
	/// <param name="id">The identifier the rows were copied under.</param>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="source">The source of the rows.</param>
	/// <param name="contentHash">The hash of the canonical rows.</param>
	/// <param name="rowCount">The number of rows.</param>
	/// <param name="fetchedAtUtc">When the rows were fetched, in UTC.</param>
	private DatasetSnapshot(DatasetSnapshotId id, AreaCode areaCode, SourceKind source, ContentHash contentHash, int rowCount, DateTime fetchedAtUtc)
		: base(id)
	{
		AreaCode = areaCode;
		Source = source;
		ContentHash = contentHash;
		RowCount = rowCount;
		FetchedAtUtc = fetchedAtUtc;
		Status = SnapshotStatus.Staged;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Records a snapshot whose rows were just copied.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="source">The source of the rows.</param>
	/// <param name="contentHash">The hash of the canonical rows.</param>
	/// <param name="rowCount">The number of rows; an empty snapshot is staged and later refused by the guard.</param>
	/// <param name="fetchedAt">When the rows were fetched.</param>
	/// <returns>A staged snapshot, or a <see cref="CoverageAreaErrors.RowCountInvalid"/> failure for a negative count.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="areaCode"/> or <paramref name="contentHash"/> is <see langword="null"/>.</exception>
	public static Result<DatasetSnapshot> Stage(AreaCode areaCode, SourceKind source, ContentHash contentHash, int rowCount, DateTimeOffset fetchedAt)
	{
		return Stage(DatasetSnapshotId.New(), areaCode, source, contentHash, rowCount, fetchedAt);
	}

	/// <summary>
	/// Records a snapshot under the identifier its rows were copied with: the rows of a snapshot are written before the hash and the
	/// count that the snapshot records are known, so the caller chooses the identifier first.
	/// </summary>
	/// <param name="id">The identifier the rows were copied under.</param>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="source">The source of the rows.</param>
	/// <param name="contentHash">The hash of the canonical rows.</param>
	/// <param name="rowCount">The number of rows; an empty snapshot is staged and later refused by the guard.</param>
	/// <param name="fetchedAt">When the rows were fetched.</param>
	/// <returns>A staged snapshot, or a <see cref="CoverageAreaErrors.RowCountInvalid"/> failure for a negative count.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static Result<DatasetSnapshot> Stage(DatasetSnapshotId id, AreaCode areaCode, SourceKind source, ContentHash contentHash, int rowCount, DateTimeOffset fetchedAt)
	{
		ArgumentNullException.ThrowIfNull(id);
		ArgumentNullException.ThrowIfNull(areaCode);
		ArgumentNullException.ThrowIfNull(contentHash);
		if (rowCount < 0)
		{
			return Result.Failure<DatasetSnapshot>(CoverageAreaErrors.RowCountInvalid);
		}

		return new DatasetSnapshot(id, areaCode, source, contentHash, rowCount, fetchedAt.UtcDateTime);
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Records that the parsers and shape checks passed.
	/// </summary>
	/// <returns>Success, or a <see cref="ResultExceptionType.Conflict"/> failure unless the snapshot is staged.</returns>
	public Result MarkValidated() => MoveTo(SnapshotStatus.Validated, SnapshotStatus.Staged);

	/// <summary>
	/// Records that the coverage area published the snapshot.
	/// </summary>
	/// <returns>Success, or a <see cref="ResultExceptionType.Conflict"/> failure unless the snapshot is validated.</returns>
	public Result MarkPublished() => MoveTo(SnapshotStatus.Published, SnapshotStatus.Validated);

	/// <summary>
	/// Records that an admin approved a rejected snapshot and the coverage area published it.
	/// </summary>
	/// <returns>Success, or a <see cref="ResultExceptionType.Conflict"/> failure unless the snapshot is rejected.</returns>
	public Result ApprovePublication() => MoveTo(SnapshotStatus.Published, SnapshotStatus.Rejected);

	/// <summary>
	/// Checks that an admin may discard the snapshot: only a rejected one may go, because every other snapshot is on its way to
	/// being served, is served, or is history the cleanup removes. The caller deletes the snapshot with its rows after a success;
	/// the aggregate keeps its status, because a discarded snapshot no longer exists.
	/// </summary>
	/// <returns>Success, or a <see cref="ResultExceptionType.Conflict"/> failure unless the snapshot is rejected.</returns>
	public Result Discard()
	{
		return Status == SnapshotStatus.Rejected
			? Result.Success()
			: Result.Failure(DatasetSnapshotErrors.DiscardNotAllowed(Status), ResultExceptionType.Conflict);
	}

	/// <summary>
	/// Records that a newer snapshot of the same area and source was published.
	/// </summary>
	/// <returns>Success, or a <see cref="ResultExceptionType.Conflict"/> failure unless the snapshot is published.</returns>
	public Result MarkSuperseded() => MoveTo(SnapshotStatus.Superseded, SnapshotStatus.Published);

	/// <summary>
	/// Records that invalid rows or the publication guard refused the snapshot.
	/// </summary>
	/// <param name="reason">Why the snapshot was refused.</param>
	/// <returns>Success, or a <see cref="ResultExceptionType.Conflict"/> failure unless the snapshot is staged or validated.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
	public Result Reject(FailureCode reason)
	{
		ArgumentNullException.ThrowIfNull(reason);
		var moved = MoveTo(SnapshotStatus.Rejected, SnapshotStatus.Staged, SnapshotStatus.Validated);
		if (moved.IsSuccess)
		{
			RejectionCode = reason;
		}

		return moved;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Moves the snapshot to a status when its current one allows it.
	/// </summary>
	/// <param name="target">The status asked for.</param>
	/// <param name="allowedFrom">The statuses the move may start from.</param>
	/// <returns>Success, or a <see cref="DatasetSnapshotErrors.TransitionNotAllowed"/> conflict.</returns>
	private Result MoveTo(SnapshotStatus target, params SnapshotStatus[] allowedFrom)
	{
		if (!allowedFrom.Contains(Status))
		{
			return Result.Failure(DatasetSnapshotErrors.TransitionNotAllowed(Status, target), ResultExceptionType.Conflict);
		}

		Status = target;
		Version++;
		return Result.Success();
	}
	#endregion
}
