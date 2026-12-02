using Pivot.Framework.Domain.DomainEvents;

namespace ParkingTracker.Domain.Features.CoverageAreas.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Raised when a refresh job of a coverage area gets a new schedule, so the jobs host re-registers its recurring job.
///
///              The payload is primitive, and the only public constructor takes <c>Id</c> and <c>OccurredOnUtc</c>: the outbox's
///              Newtonsoft deserialiser binds that constructor by name, so a redelivered event keeps its identifier.
/// </summary>
public sealed record CoverageAreaScheduleChangedDomainEvent : DomainEvent
{
	#region Properties
	/// <summary>
	/// Gets the identifier of the coverage area.
	/// </summary>
	public Guid CoverageAreaId { get; }

	/// <summary>
	/// Gets the code of the area, which names its jobs.
	/// </summary>
	public string AreaCode { get; }

	/// <summary>
	/// Gets the refresh job, a <c>RefreshJob</c> name.
	/// </summary>
	public string Job { get; }

	/// <summary>
	/// Gets the new cron expression, in Europe/Brussels time.
	/// </summary>
	public string CronExpression { get; }

	/// <summary>
	/// Gets a value indicating whether the job runs on its schedule.
	/// </summary>
	public bool Enabled { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CoverageAreaScheduleChangedDomainEvent"/> class.
	/// </summary>
	/// <param name="id">The identifier of the event, never <see cref="Guid.Empty"/>.</param>
	/// <param name="occurredOnUtc">When the event occurred, in UTC.</param>
	/// <param name="coverageAreaId">The identifier of the coverage area.</param>
	/// <param name="areaCode">The code of the area, which names its jobs.</param>
	/// <param name="job">The refresh job, a <c>RefreshJob</c> name.</param>
	/// <param name="cronExpression">The new cron expression, in Europe/Brussels time.</param>
	/// <param name="enabled">A value indicating whether the job runs on its schedule.</param>
	/// <exception cref="ArgumentException"><paramref name="id"/> is empty, or <paramref name="occurredOnUtc"/> is not UTC.</exception>
	public CoverageAreaScheduleChangedDomainEvent(Guid id, DateTime occurredOnUtc, Guid coverageAreaId, string areaCode, string job, string cronExpression, bool enabled)
		: base(id, occurredOnUtc)
	{
		CoverageAreaId = coverageAreaId;
		AreaCode = areaCode;
		Job = job;
		CronExpression = cronExpression;
		Enabled = enabled;
	}
	#endregion
}
