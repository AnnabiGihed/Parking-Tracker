using Hangfire;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.RefreshJobs.Features.Availability;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Events;

namespace ParkingTracker.RefreshJobs.Features.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Rebuilds the street segments of an area when its zones are published, by a refresh or by an administrator's approval,
///              so a new snapshot does not wait for the daily run. The outbox drain of this host dispatches the event the API or the
///              jobs wrote; the handler only enqueues the one-area rebuild. It throws when the area is unknown, so the drain retries.
/// </summary>
public sealed class ZonesPublishedHandler : INotificationHandler<DomainEventNotification<DatasetPublishedDomainEvent>>
{
	#region Fields
	/// <summary>
	/// Creates the Hangfire job.
	/// </summary>
	private readonly IBackgroundJobClient client;

	/// <summary>
	/// Creates the scope in which the area is read.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ZonesPublishedHandler"/> class.
	/// </summary>
	/// <param name="client">Creates the Hangfire job.</param>
	/// <param name="scopeFactory">Creates the scope in which the area is read.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ZonesPublishedHandler(IBackgroundJobClient client, IServiceScopeFactory scopeFactory)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(scopeFactory);
		this.client = client;
		this.scopeFactory = scopeFactory;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	/// <exception cref="InvalidOperationException">The area of the event does not exist.</exception>
	public async Task Handle(DomainEventNotification<DatasetPublishedDomainEvent> notification, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(notification);
		var domainEvent = notification.DomainEvent;
		if (!string.Equals(domainEvent.Source, nameof(SourceKind.Zones), StringComparison.Ordinal))
		{
			return;
		}

		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var area = await scope.ServiceProvider.GetRequiredService<ICoverageAreaRepository>().FindByIdAsync(new CoverageAreaId(domainEvent.CoverageAreaId), cancellationToken).ConfigureAwait(false)
				?? throw new InvalidOperationException($"The area {domainEvent.CoverageAreaId} of the published zones does not exist.");
			var areaCode = area.Code.Value;
			_ = client.Enqueue<AvailabilitySegmentsJob>(job => job.RunAsync(areaCode, CancellationToken.None));
		}
	}
	#endregion
}
