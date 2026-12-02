using Pivot.Framework.Domain.DomainEvents;

namespace ParkingTracker.Domain.Features.CoverageAreas.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Raised when the fingerprints of the City of Brussels sector documents changed, so the street lists can be reviewed against them.
///
///              The payload is primitive, and the only public constructor takes <c>Id</c> and <c>OccurredOnUtc</c>: the outbox's
///              Newtonsoft deserialiser binds that constructor by name, so a redelivered event keeps its identifier.
/// </summary>
public sealed record OfficialListChangedDomainEvent : DomainEvent
{
	#region Properties
	/// <summary>
	/// Gets the identifier of the coverage area.
	/// </summary>
	public Guid CoverageAreaId { get; }

	/// <summary>
	/// Gets the code of the area.
	/// </summary>
	public string AreaCode { get; }

	/// <summary>
	/// Gets the identifier of the snapshot with the new fingerprints.
	/// </summary>
	public Guid SnapshotId { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OfficialListChangedDomainEvent"/> class.
	/// </summary>
	/// <param name="id">The identifier of the event, never <see cref="Guid.Empty"/>.</param>
	/// <param name="occurredOnUtc">When the event occurred, in UTC.</param>
	/// <param name="coverageAreaId">The identifier of the coverage area.</param>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="snapshotId">The identifier of the snapshot with the new fingerprints.</param>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="occurredOnUtc"/> is not UTC.</exception>
	public OfficialListChangedDomainEvent(Guid id, DateTime occurredOnUtc, Guid coverageAreaId, string areaCode, Guid snapshotId)
		: base(id, occurredOnUtc)
	{
		CoverageAreaId = coverageAreaId;
		AreaCode = areaCode;
		SnapshotId = snapshotId;
	}
	#endregion
}
