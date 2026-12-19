using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.RefreshJobs.Features.Availability;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Events;

namespace ParkingTracker.RefreshJobs.Tests.Features.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the handler that rebuilds the availability segments of an area when its zones are published (ADR-0045 section 1):
///              the publication of the zones enqueues one rebuild of that area, the publication of another source enqueues nothing, and
///              an unknown area throws so the outbox drain retries. The Hangfire server is stopped, so the enqueued job stays in the queue.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ZonesPublishedHandlerTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ZonesPublishedHandlerTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ZonesPublishedHandlerTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that the publication of the zones of an area enqueues one rebuild that names the area.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ZonesPublished_ShouldEnqueueTheRebuildOfThatArea()
	{
		await using var harness = await StartAsync();
		var area = await FindAreaAsync(harness, "ixelles");

		await HandlerOf(harness).Handle(new DomainEventNotification<DatasetPublishedDomainEvent>(Published(area, nameof(SourceKind.Zones))), CancellationToken.None);

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job")).Should().Be(1L);
		var invocation = Convert.ToString(await harness.ScalarAsync("SELECT \"invocationdata\"::text FROM hangfire.job"), System.Globalization.CultureInfo.InvariantCulture);
		invocation.Should().Contain(nameof(AvailabilitySegmentsJob)).And.Contain("ixelles");
		(await harness.ScalarAsync("SELECT \"statename\" FROM hangfire.job")).Should().Be("Enqueued");
	}

	/// <summary>
	/// Verifies that the publication of any other source enqueues nothing.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("Spaces")]
	[InlineData("CarParks")]
	[InlineData("Rules")]
	public async Task Handle_AnotherSourcePublished_ShouldEnqueueNothing(string source)
	{
		await using var harness = await StartAsync();
		var area = await FindAreaAsync(harness, "ixelles");

		await HandlerOf(harness).Handle(new DomainEventNotification<DatasetPublishedDomainEvent>(Published(area, source)), CancellationToken.None);

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job")).Should().Be(0L);
	}

	/// <summary>
	/// Verifies that the publication of the zones of an area that does not exist throws and enqueues nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_UnknownArea_ShouldThrowAndEnqueueNothing()
	{
		await using var harness = await StartAsync();

		var act = () => HandlerOf(harness).Handle(new DomainEventNotification<DatasetPublishedDomainEvent>(Published(Guid.NewGuid(), nameof(SourceKind.Zones))), CancellationToken.None);

		await act.Should().ThrowAsync<InvalidOperationException>();
		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job")).Should().Be(0L);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the jobs host without its Hangfire server and without the jobs the start-up queued.
	/// </summary>
	/// <returns>The harness.</returns>
	private async Task<JobsHostHarness> StartAsync()
	{
		var harness = await JobsHostHarness.PrepareAsync(server, HangfireServerRemoval.Remove).ConfigureAwait(false);
		await harness.StartAsync().ConfigureAwait(false);
		await harness.ExecuteAsync("DELETE FROM hangfire.job").ConfigureAwait(false);
		await harness.ExecuteAsync("DELETE FROM hangfire.jobqueue").ConfigureAwait(false);
		return harness;
	}

	/// <summary>
	/// Resolves the handler of the host.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The handler.</returns>
	private static INotificationHandler<DomainEventNotification<DatasetPublishedDomainEvent>> HandlerOf(JobsHostHarness harness)
	{
		return harness.Host.Services.GetRequiredService<INotificationHandler<DomainEventNotification<DatasetPublishedDomainEvent>>>();
	}

	/// <summary>
	/// Finds the identifier of a seeded area.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="code">The area code.</param>
	/// <returns>The identifier.</returns>
	private static async Task<Guid> FindAreaAsync(JobsHostHarness harness, string code)
	{
		using var services = harness.CreateOwnerServices();
		var area = await services.GetRequiredService<ICoverageAreaRepository>().FindByCodeAsync(AreaCode.Create(code).Value).ConfigureAwait(false);
		return area!.Id.Value;
	}

	/// <summary>
	/// Creates the event of a publication.
	/// </summary>
	/// <param name="areaId">The identifier of the area.</param>
	/// <param name="source">The source name.</param>
	/// <returns>The event.</returns>
	private static DatasetPublishedDomainEvent Published(Guid areaId, string source)
	{
		return new DatasetPublishedDomainEvent(Guid.NewGuid(), DateTime.UtcNow, areaId, source, Guid.NewGuid(), 10, null);
	}
	#endregion
}
