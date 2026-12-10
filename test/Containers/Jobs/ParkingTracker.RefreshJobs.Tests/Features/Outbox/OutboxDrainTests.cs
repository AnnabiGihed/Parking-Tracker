using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Events;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Tests.Features.Outbox;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the outbox drain of the jobs host (ADR-0012) on a real PostGIS database, run as the role
///              <c>pt_jobs</c>: a message that another process wrote is claimed, dispatched to its handler once, marked processed
///              and recorded in the inbox; a message the inbox has seen is marked processed again without a second dispatch; and a
///              message whose type is unknown records its failure and retries without writing a failure event the in-process
///              publisher would refuse.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class OutboxDrainTests
{
	#region Constants
	/// <summary>
	/// How long a test waits for the drain, which polls every second.
	/// </summary>
	private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(30);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OutboxDrainTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public OutboxDrainTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Drain Tests
	/// <summary>
	/// Verifies that a message written by another process is dispatched once, marked processed and recorded in the inbox.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Drain_AMessageWrittenByAnotherProcess_ShouldDispatchItAndRecordTheInbox()
	{
		var handler = new RecordingHandler();
		await using var harness = await JobsHostHarness.PrepareAsync(server, services => services.AddSingleton<INotificationHandler<DomainEventNotification<RefreshRequestedDomainEvent>>>(handler));
		await harness.StartAsync();

		var eventId = await WriteRefreshRequestAsync(harness);

		var processed = await JobsHostHarness.WaitUntilAsync(() => IsProcessedAsync(harness, eventId), DrainTimeout);
		processed.Should().BeTrue();
		(await harness.ScalarAsync($"SELECT \"ProcessedAtUtc\" IS NOT NULL FROM \"OutboxMessages\" WHERE \"Id\" = '{eventId}'")).Should().Be(true);
		(await harness.ScalarAsync($"SELECT count(*) FROM \"OutboxMessageConsumers\" WHERE \"Id\" = '{eventId}' AND \"Name\" = 'InProcessMessagePublisher'")).Should().Be(1L);
		handler.Received.Should().ContainSingle().Which.Should().Be(eventId);
	}

	/// <summary>
	/// Verifies that a message the inbox has seen is marked processed again without a second dispatch.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Drain_AMessageSeenBefore_ShouldNotDispatchItAgain()
	{
		var handler = new RecordingHandler();
		await using var harness = await JobsHostHarness.PrepareAsync(server, services => services.AddSingleton<INotificationHandler<DomainEventNotification<RefreshRequestedDomainEvent>>>(handler));
		await harness.StartAsync();
		var eventId = await WriteRefreshRequestAsync(harness);
		(await JobsHostHarness.WaitUntilAsync(() => IsProcessedAsync(harness, eventId), DrainTimeout)).Should().BeTrue();

		await harness.ExecuteAsync($"UPDATE \"OutboxMessages\" SET \"Processed\" = false, \"ProcessedAtUtc\" = NULL WHERE \"Id\" = '{eventId}'");

		(await JobsHostHarness.WaitUntilAsync(() => IsProcessedAsync(harness, eventId), DrainTimeout)).Should().BeTrue();
		handler.Received.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a message of an unknown type records its failure and is retried, and that no failure event is written.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Drain_AnUnknownEventType_ShouldRecordTheFailureWithoutAFailureEvent()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.StartAsync();
		var id = Guid.NewGuid();
		await harness.ExecuteAsync(
			$"INSERT INTO \"OutboxMessages\" (\"Id\", \"Payload\", \"EventType\", \"CreatedAtUtc\", \"RetryCount\", \"Processed\", \"Kind\") VALUES ('{id}', '{{}}', 'Nope.Nope, Nope', now(), 0, false, 1)");

		var failed = await JobsHostHarness.WaitUntilAsync(
			async () => Convert.ToInt64(await harness.ScalarAsync($"SELECT count(*) FROM \"OutboxMessages\" WHERE \"Id\" = '{id}' AND \"RetryCount\" >= 1 AND \"LastError\" IS NOT NULL").ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture) == 1,
			DrainTimeout);

		failed.Should().BeTrue();
		(await harness.ScalarAsync("SELECT count(*) FROM \"OutboxMessages\" WHERE \"EventType\" LIKE '%OutboxMessageFailedEvent%'")).Should().Be(0L);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes a refresh request on the City of Brussels the way another process would: through the owner connection, with the
	/// outbox row in the same save.
	/// </summary>
	/// <param name="harness">The harness of the running host.</param>
	/// <returns>The identifier of the event, which is the identifier of the outbox message.</returns>
	private static async Task<Guid> WriteRefreshRequestAsync(JobsHostHarness harness)
	{
		using var owner = harness.CreateOwnerServices();
		var area = (await owner.GetRequiredService<ICoverageAreaRepository>().FindByCodeAsync(AreaCode.Create("bruxelles").Value).ConfigureAwait(false))!;
		area.RequestRefresh(RefreshJob.Daily, DateTimeOffset.UtcNow).IsSuccess.Should().BeTrue();
		(await owner.GetRequiredService<IUnitOfWork>().SaveChangesAsync().ConfigureAwait(false)).IsSuccess.Should().BeTrue();
		var id = await harness.ScalarAsync("SELECT \"Id\" FROM \"OutboxMessages\" WHERE \"EventType\" LIKE '%RefreshRequestedDomainEvent%' ORDER BY \"CreatedAtUtc\" DESC LIMIT 1").ConfigureAwait(false);
		return (Guid)id!;
	}

	/// <summary>
	/// Tells whether the drain has marked a message processed.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="id">The identifier of the message.</param>
	/// <returns><see langword="true"/> when the message is processed.</returns>
	private static async Task<bool> IsProcessedAsync(JobsHostHarness harness, Guid id)
	{
		return await harness.ScalarAsync($"SELECT \"Processed\" FROM \"OutboxMessages\" WHERE \"Id\" = '{id}'").ConfigureAwait(false) is true;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Records the identifier of every refresh request the drain dispatches to it.
	/// </summary>
	private sealed class RecordingHandler : INotificationHandler<DomainEventNotification<RefreshRequestedDomainEvent>>
	{
		#region Properties
		/// <summary>
		/// Gets the identifiers of the events received.
		/// </summary>
		public ConcurrentBag<Guid> Received { get; } = [];
		#endregion

		#region Public Methods
		/// <inheritdoc />
		public Task Handle(DomainEventNotification<RefreshRequestedDomainEvent> notification, CancellationToken cancellationToken)
		{
			Received.Add(notification.DomainEvent.Id);
			return Task.CompletedTask;
		}
		#endregion
	}
	#endregion
}
