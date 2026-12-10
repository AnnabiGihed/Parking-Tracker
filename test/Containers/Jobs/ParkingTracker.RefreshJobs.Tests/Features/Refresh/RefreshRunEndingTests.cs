using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that a refresh run never stays running because of a failure that is not a crash (architecture 5.6), through the real
///              host and a real database: when the run cannot be finished it is abandoned and the failure is returned, and when a run has
///              been running for longer than the stuck age the next start of its job abandons it and starts.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RefreshRunEndingTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRunEndingTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RefreshRunEndingTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Finish Tests
	/// <summary>
	/// Verifies that a run whose finish fails in the database is abandoned, not left running, and that the failure is returned.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheFinishFails_ShouldAbandonTheRunAndReturnTheFailure()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		await host.Harness.ExecuteAsync("CREATE FUNCTION fail_finish() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'the finish is refused'; END $$");
		await host.Harness.ExecuteAsync("CREATE TRIGGER fail_finish BEFORE UPDATE ON refresh_runs FOR EACH ROW WHEN (NEW.\"Status\" IN ('Succeeded', 'Failed')) EXECUTE FUNCTION fail_finish()");

		var result = await host.RunRegionAsync();

		result.IsFailure.Should().BeTrue();
		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Status\" = 'Running'")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Status\" = 'Abandoned'")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that a step callback that throws still ends the run.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WhenTheStartedCallbackThrows_ShouldStillFinishTheRun()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());

		var result = await host.RunRegionAsync(null, _ => throw new InvalidOperationException("the callback failed"));

		result.IsFailure.Should().BeFalse();
		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Status\" = 'Running'")).Should().Be(0);
	}
	#endregion

	#region Stuck Run Tests
	/// <summary>
	/// Verifies that a run that has been running for three hours is abandoned by the next start of its job, which then runs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithARunStuckForThreeHours_ShouldAbandonItAndRun()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		await StartRunningAsync(host);
		await host.Harness.ExecuteAsync("UPDATE refresh_runs SET \"StartedAtUtc\" = now() - interval '3 hours'");

		var result = await host.RunRegionAsync();

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Status\" = 'Abandoned'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Status\" = 'Running'")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that a run that has been running for less than the stuck age still blocks its job.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithARunRunningForTenMinutes_ShouldStillRefuse()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		await StartRunningAsync(host);
		await host.Harness.ExecuteAsync("UPDATE refresh_runs SET \"StartedAtUtc\" = now() - interval '10 minutes'");

		var result = await host.RunRegionAsync();

		result.IsFailure.Should().BeTrue();
		(await host.CountAsync("SELECT count(*) FROM refresh_runs WHERE \"Status\" = 'Running'")).Should().Be(1);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a daily run of the region and leaves it running.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <returns>A task that completes when the run has started.</returns>
	private static async Task StartRunningAsync(PipelineHost host)
	{
		using var scope = host.Services.CreateScope();
		var started = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new StartRefreshRunCommand(AreaCode.RegionValue, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), null)).ConfigureAwait(false);
		started.IsSuccess.Should().BeTrue();
	}
	#endregion
}
