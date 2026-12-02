using Pivot.Framework.Domain.DomainEvents;

namespace ParkingTracker.Domain.Features.CoverageAreas.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Raised when an admin asks for a refresh job of a coverage area to run now, so the jobs host enqueues it.
///
///              The payload is primitive, and the only public constructor takes <c>Id</c> and <c>OccurredOnUtc</c>: the outbox's
///              Newtonsoft deserialiser binds that constructor by name, so a redelivered event keeps its identifier.
/// </summary>
public sealed record RefreshRequestedDomainEvent : DomainEvent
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
	/// Gets the refresh job, a <c>RefreshJob</c> name.
	/// </summary>
	public string Job { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRequestedDomainEvent"/> class.
	/// </summary>
	/// <param name="id">The identifier of the event, never <see cref="Guid.Empty"/>.</param>
	/// <param name="occurredOnUtc">When the event occurred, in UTC.</param>
	/// <param name="coverageAreaId">The identifier of the coverage area.</param>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="job">The refresh job, a <c>RefreshJob</c> name.</param>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="occurredOnUtc"/> is not UTC.</exception>
	public RefreshRequestedDomainEvent(Guid id, DateTime occurredOnUtc, Guid coverageAreaId, string areaCode, string job)
		: base(id, occurredOnUtc)
	{
		CoverageAreaId = coverageAreaId;
		AreaCode = areaCode;
		Job = job;
	}
	#endregion
}
