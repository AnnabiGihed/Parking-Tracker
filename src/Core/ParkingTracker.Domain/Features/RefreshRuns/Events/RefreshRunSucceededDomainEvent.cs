using Pivot.Framework.Domain.DomainEvents;

namespace ParkingTracker.Domain.Features.RefreshRuns.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Raised when a refresh run published or verified every required source.
///
///              The payload is primitive, and the only public constructor takes <c>Id</c> and <c>OccurredOnUtc</c>: the outbox's
///              Newtonsoft deserialiser binds that constructor by name, so a redelivered event keeps its identifier.
/// </summary>
public sealed record RefreshRunSucceededDomainEvent : DomainEvent
{
	#region Properties
	/// <summary>
	/// Gets the identifier of the run.
	/// </summary>
	public Guid RefreshRunId { get; }

	/// <summary>
	/// Gets the code of the refreshed area.
	/// </summary>
	public string AreaCode { get; }

	/// <summary>
	/// Gets the attempt number for the scheduled date, from 1.
	/// </summary>
	public int Attempt { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRunSucceededDomainEvent"/> class.
	/// </summary>
	/// <param name="id">The identifier of the event, never <see cref="Guid.Empty"/>.</param>
	/// <param name="occurredOnUtc">When the event occurred, in UTC.</param>
	/// <param name="refreshRunId">The identifier of the run.</param>
	/// <param name="areaCode">The code of the refreshed area.</param>
	/// <param name="attempt">The attempt number for the scheduled date, from 1.</param>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="occurredOnUtc"/> is not UTC.</exception>
	public RefreshRunSucceededDomainEvent(Guid id, DateTime occurredOnUtc, Guid refreshRunId, string areaCode, int attempt)
		: base(id, occurredOnUtc)
	{
		RefreshRunId = refreshRunId;
		AreaCode = areaCode;
		Attempt = attempt;
	}
	#endregion
}
