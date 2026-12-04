using Pivot.Framework.Application.Abstractions.Messaging;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using Pivot.Framework.Application.Abstractions.Messaging.Events;

namespace ParkingTracker.RefreshJobs.Features.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Applies a schedule an administrator changed (architecture 5.5). The outbox drain dispatches the
///              <see cref="CoverageAreaScheduleChangedDomainEvent"/> the API wrote; the handler synchronizes the recurring jobs with the
///              stored schedules again, which adds, updates or removes the job of that area. A failure is thrown so the drain retries the message.
/// </summary>
public sealed class CoverageAreaScheduleChangedHandler : INotificationHandler<DomainEventNotification<CoverageAreaScheduleChangedDomainEvent>>
{
	#region Fields
	/// <summary>
	/// Synchronizes the recurring jobs with the stored schedules.
	/// </summary>
	private readonly RecurringJobSynchronizer synchronizer;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CoverageAreaScheduleChangedHandler"/> class.
	/// </summary>
	/// <param name="synchronizer">Synchronizes the recurring jobs with the stored schedules.</param>
	/// <exception cref="ArgumentNullException"><paramref name="synchronizer"/> is <see langword="null"/>.</exception>
	public CoverageAreaScheduleChangedHandler(RecurringJobSynchronizer synchronizer)
	{
		ArgumentNullException.ThrowIfNull(synchronizer);
		this.synchronizer = synchronizer;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task Handle(DomainEventNotification<CoverageAreaScheduleChangedDomainEvent> notification, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(notification);
		_ = await synchronizer.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
