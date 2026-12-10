using Hangfire;
using Hangfire.Common;
using Hangfire.Server;
using Hangfire.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Events;

namespace ParkingTracker.RefreshJobs.Tests.Features.Events;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the two handlers the outbox drain dispatches to in the jobs host (architecture 5.5): a refresh request
///              enqueues the matching Hangfire job once, marked manual; a request nothing serves throws so the drain retries it; a
///              schedule change synchronizes the recurring jobs again; and a run of a job with the manual marker records the
///              trigger <c>Manual</c>. The Hangfire server is stopped before the handlers run, so the enqueued job stays in the queue.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RefreshEventHandlerTests
{
	#region Fields
	/// <summary>
	/// How long a test waits for the outbox drain to handle the events of the start-up seeding.
	/// </summary>
	private static readonly TimeSpan OutboxTimeout = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshEventHandlerTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RefreshEventHandlerTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Refresh Request Tests
	/// <summary>
	/// Verifies that a request for the daily job of the region and one for a municipality each enqueue their own job, with the
	/// manual marker.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="job">The job name.</param>
	/// <param name="jobType">The part of the job type the invocation names.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("region", "Daily", "RegionRefreshJob")]
	[InlineData("region", "Roadworks", "RoadworksRefreshJob")]
	[InlineData("bruxelles", "Daily", "MunicipalityRefreshJob")]
	[InlineData("bruxelles", "CityDocuments", "CityDocumentsCheckJob")]
	public async Task RefreshRequested_ShouldEnqueueTheMatchingJobMarkedManual(string area, string job, string jobType)
	{
		await using var harness = await StartWithoutHangfireServerAsync();
		var handler = harness.Host.Services.GetRequiredService<INotificationHandler<DomainEventNotification<RefreshRequestedDomainEvent>>>();

		await handler.Handle(new DomainEventNotification<RefreshRequestedDomainEvent>(NewRequest(area, job)), CancellationToken.None);

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job")).Should().Be(1L);
		(await harness.ScalarAsync("SELECT \"statename\" FROM hangfire.job")).Should().Be("Enqueued");
		Convert.ToString(await harness.ScalarAsync("SELECT \"invocationdata\"::text FROM hangfire.job"), System.Globalization.CultureInfo.InvariantCulture).Should().Contain(jobType);
		Convert.ToString(await harness.ScalarAsync($"SELECT \"value\" FROM hangfire.jobparameter WHERE \"name\" = '{RefreshJobRunner.ManualParameter}'"), System.Globalization.CultureInfo.InvariantCulture).Should().Contain(bool.TrueString);
		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.jobqueue")).Should().Be(1L);
	}

	/// <summary>
	/// Verifies that a request nothing serves throws, so the drain retries the message, and creates no job.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="job">The job name.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("region", "CityDocuments")]
	[InlineData("region", "Nope")]
	[InlineData("nowhere", "Daily")]
	public async Task RefreshRequested_NothingServesIt_ShouldThrowAndEnqueueNothing(string area, string job)
	{
		await using var harness = await StartWithoutHangfireServerAsync();
		var handler = harness.Host.Services.GetRequiredService<INotificationHandler<DomainEventNotification<RefreshRequestedDomainEvent>>>();

		var act = () => handler.Handle(new DomainEventNotification<RefreshRequestedDomainEvent>(NewRequest(area, job)), CancellationToken.None);

		await act.Should().ThrowAsync<InvalidOperationException>();
		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job")).Should().Be(0L);
	}
	#endregion

	#region Schedule Change Tests
	/// <summary>
	/// Verifies that a schedule change is applied: the job of a disabled schedule leaves Hangfire and returns when it is enabled
	/// again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ScheduleChanged_ShouldSynchronizeTheRecurringJobsOfTheArea()
	{
		await using var harness = await StartWithoutHangfireServerAsync();
		var handler = harness.Host.Services.GetRequiredService<INotificationHandler<DomainEventNotification<CoverageAreaScheduleChangedDomainEvent>>>();

		// The start-up seeding of the 20 areas writes schedule-changed events whose handler synchronizes again; wait for the
		// drain so that it cannot see the disabled schedule before the test looks at the registration the start-up made.
		(await JobsHostHarness.WaitUntilAsync(() => IsOutboxDrainedAsync(harness), OutboxTimeout)).Should().BeTrue();
		await harness.ExecuteAsync("UPDATE coverage_areas SET \"Schedules\" = jsonb_set(\"Schedules\", '{Roadworks,Enabled}', 'false') WHERE \"Code\" = 'region'");
		(await RecurringCountAsync(harness, "refresh:roadworks")).Should().Be(1L, "the start-up registered it before the change");

		await handler.Handle(new DomainEventNotification<CoverageAreaScheduleChangedDomainEvent>(NewScheduleChange("region", "Roadworks", enabled: false)), CancellationToken.None);

		(await RecurringCountAsync(harness, "refresh:roadworks")).Should().Be(0L);

		await harness.ExecuteAsync("UPDATE coverage_areas SET \"Schedules\" = jsonb_set(\"Schedules\", '{Roadworks,Enabled}', 'true') WHERE \"Code\" = 'region'");
		await handler.Handle(new DomainEventNotification<CoverageAreaScheduleChangedDomainEvent>(NewScheduleChange("region", "Roadworks", enabled: true)), CancellationToken.None);

		(await RecurringCountAsync(harness, "refresh:roadworks")).Should().Be(1L);
	}
	#endregion

	#region Run Trigger Tests
	/// <summary>
	/// Verifies that the run of a job that carries the manual marker records the trigger Manual, and a job without it Scheduled.
	/// </summary>
	/// <param name="manual">Whether the job carries the marker.</param>
	/// <param name="trigger">The trigger the run records.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true, "Manual")]
	[InlineData(false, "Scheduled")]
	public async Task Runner_ShouldRecordTheTriggerOfTheJob(bool manual, string trigger)
	{
		var upstream = new RecordedUpstreamHandler().WithWorks();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		var runner = host.Services.GetRequiredService<RefreshJobRunner>();
		var connection = Substitute.For<IStorageConnection>();
		_ = connection.GetJobParameter("1", RefreshJobRunner.ManualParameter).Returns(manual ? "\"True\"" : null);
		var context = new PerformContext(null, connection, new BackgroundJob("1", Job.FromExpression<RoadworksRefreshJob>(job => job.RunAsync(null, CancellationToken.None)), DateTime.UtcNow), Substitute.For<IJobCancellationToken>());

		await runner.RunAsync(RefreshPlan.Roadworks, context, CancellationToken.None);

		(await host.CountAsync($"SELECT count(*) FROM refresh_runs WHERE \"Trigger\" = '{trigger}'")).Should().Be(1);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the jobs host without its Hangfire server, so a job that a handler enqueues stays enqueued.
	/// </summary>
	/// <returns>The harness.</returns>
	private async Task<JobsHostHarness> StartWithoutHangfireServerAsync()
	{
		var harness = await JobsHostHarness.PrepareAsync(server, RemoveHangfireServer).ConfigureAwait(false);
		await harness.StartAsync().ConfigureAwait(false);
		await harness.ExecuteAsync("DELETE FROM hangfire.job").ConfigureAwait(false);
		return harness;
	}

	/// <summary>
	/// Creates the event of a refresh request.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="job">The job name.</param>
	/// <returns>The event.</returns>
	private static RefreshRequestedDomainEvent NewRequest(string area, string job)
	{
		return new RefreshRequestedDomainEvent(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), area, job);
	}

	/// <summary>
	/// Creates the event of a schedule change.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="job">The job name.</param>
	/// <param name="enabled">The new enabled flag.</param>
	/// <returns>The event.</returns>
	private static CoverageAreaScheduleChangedDomainEvent NewScheduleChange(string area, string job, bool enabled)
	{
		return new CoverageAreaScheduleChangedDomainEvent(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), area, job, "0 6 * * *", enabled);
	}

	/// <summary>
	/// Tells whether the outbox drain has handled every event in the outbox.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns><see langword="true"/> when no event is left unprocessed.</returns>
	private static async Task<bool> IsOutboxDrainedAsync(JobsHostHarness harness)
	{
		var left = await harness.ScalarAsync("SELECT count(*) FROM \"OutboxMessages\" WHERE NOT \"Processed\"").ConfigureAwait(false);
		return Convert.ToInt64(left, System.Globalization.CultureInfo.InvariantCulture) == 0;
	}

	/// <summary>
	/// Counts the recurring job with an identifier.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="id">The recurring job identifier.</param>
	/// <returns>The count.</returns>
	private static async Task<long> RecurringCountAsync(JobsHostHarness harness, string id)
	{
		return Convert.ToInt64(await harness.ScalarAsync($"SELECT count(*) FROM hangfire.\"set\" WHERE \"key\" = 'recurring-jobs' AND \"value\" = '{id}'").ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// Removes the registration of the Hangfire server before the host is built.
	/// </summary>
	/// <remarks>
	/// Hangfire registers its server as a transient hosted service, so stopping the instances resolved after start-up stops new,
	/// never-started copies while the running server still picks the job up.
	/// </remarks>
	/// <param name="services">The services of the jobs host.</param>
	private static void RemoveHangfireServer(IServiceCollection services)
	{
		var servers = services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationFactory?.Method.ReturnType == typeof(BackgroundJobServerHostedService)).ToList();
		servers.Should().ContainSingle("the jobs host registers exactly one Hangfire server");
		_ = services.Remove(servers[0]);
	}
	#endregion
}
