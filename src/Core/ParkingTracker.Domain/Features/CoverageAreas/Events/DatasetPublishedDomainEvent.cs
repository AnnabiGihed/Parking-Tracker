using Pivot.Framework.Domain.DomainEvents;

namespace ParkingTracker.Domain.Features.CoverageAreas.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Raised when a snapshot becomes the published dataset of a source, so the superseded snapshot can be marked and the caches dropped.
///
///              The payload is primitive, and the only public constructor takes <c>Id</c> and <c>OccurredOnUtc</c>: the outbox's
///              Newtonsoft deserialiser binds that constructor by name, so a redelivered event keeps its identifier.
/// </summary>
public sealed record DatasetPublishedDomainEvent : DomainEvent
{
	#region Properties
	/// <summary>
	/// Gets the identifier of the coverage area.
	/// </summary>
	public Guid CoverageAreaId { get; }

	/// <summary>
	/// Gets the source, a <c>SourceKind</c> name.
	/// </summary>
	public string Source { get; }

	/// <summary>
	/// Gets the identifier of the published snapshot.
	/// </summary>
	public Guid SnapshotId { get; }

	/// <summary>
	/// Gets the number of rows of the published snapshot.
	/// </summary>
	public int RowCount { get; }

	/// <summary>
	/// Gets the identifier of the snapshot published before, or <see langword="null"/> for a first publication.
	/// </summary>
	public Guid? SupersededSnapshotId { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DatasetPublishedDomainEvent"/> class.
	/// </summary>
	/// <param name="id">The identifier of the event, never <see cref="Guid.Empty"/>.</param>
	/// <param name="occurredOnUtc">When the event occurred, in UTC.</param>
	/// <param name="coverageAreaId">The identifier of the coverage area.</param>
	/// <param name="source">The source, a <c>SourceKind</c> name.</param>
	/// <param name="snapshotId">The identifier of the published snapshot.</param>
	/// <param name="rowCount">The number of rows of the published snapshot.</param>
	/// <param name="supersededSnapshotId">The identifier of the snapshot published before, or <see langword="null"/> for a first publication.</param>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="occurredOnUtc"/> is not UTC.</exception>
	public DatasetPublishedDomainEvent(Guid id, DateTime occurredOnUtc, Guid coverageAreaId, string source, Guid snapshotId, int rowCount, Guid? supersededSnapshotId)
		: base(id, occurredOnUtc)
	{
		CoverageAreaId = coverageAreaId;
		Source = source;
		SnapshotId = snapshotId;
		RowCount = rowCount;
		SupersededSnapshotId = supersededSnapshotId;
	}
	#endregion
}
