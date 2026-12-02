using Pivot.Framework.Domain.DomainEvents;

namespace ParkingTracker.Domain.Features.CoverageAreas.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Raised when a refresh found the same content as the published dataset, so only its verification moment moved forward.
///
///              The payload is primitive, and the only public constructor takes <c>Id</c> and <c>OccurredOnUtc</c>: the outbox's
///              Newtonsoft deserialiser binds that constructor by name, so a redelivered event keeps its identifier.
/// </summary>
public sealed record DatasetVerifiedUnchangedDomainEvent : DomainEvent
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
	/// Gets the identifier of the published snapshot, which stays published.
	/// </summary>
	public Guid SnapshotId { get; }

	/// <summary>
	/// Gets the new verification moment, in UTC.
	/// </summary>
	public DateTime VerifiedAtUtc { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DatasetVerifiedUnchangedDomainEvent"/> class.
	/// </summary>
	/// <param name="id">The identifier of the event, never <see cref="Guid.Empty"/>.</param>
	/// <param name="occurredOnUtc">When the event occurred, in UTC.</param>
	/// <param name="coverageAreaId">The identifier of the coverage area.</param>
	/// <param name="source">The source, a <c>SourceKind</c> name.</param>
	/// <param name="snapshotId">The identifier of the published snapshot, which stays published.</param>
	/// <param name="verifiedAtUtc">The new verification moment, in UTC.</param>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="occurredOnUtc"/> is not UTC.</exception>
	public DatasetVerifiedUnchangedDomainEvent(Guid id, DateTime occurredOnUtc, Guid coverageAreaId, string source, Guid snapshotId, DateTime verifiedAtUtc)
		: base(id, occurredOnUtc)
	{
		CoverageAreaId = coverageAreaId;
		Source = source;
		SnapshotId = snapshotId;
		VerifiedAtUtc = verifiedAtUtc;
	}
	#endregion
}
