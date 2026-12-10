using Microsoft.EntityFrameworkCore;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.RefreshRuns;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.RefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the refresh run tables and <see cref="RefreshRunRepository"/> on a real PostGIS server (ADR-0025): a run
///              with its source fetches and its period round-trips, every state change is saved with a higher version, and a
///              source can be recorded once per run.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RefreshRunRepositoryTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRunRepositoryTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RefreshRunRepositoryTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Round Trip Tests
	/// <summary>
	/// Verifies that a failed run with a published fetch and a failed fetch comes back as it was saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithFetchesAndAFailure_ShouldRoundTrip()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Zones, 1);
		var clock = new ParkingDataTestSupport.StillClock();
		var run = RefreshRun.Start(AreaCode.Create("bruxelles").Value, RefreshJob.Daily, RunTrigger.Manual, new DateOnly(2026, 12, 2), clock).Value;
		clock.Advance(TimeSpan.FromMilliseconds(1500));
		run.RecordFetch(SourceFetchReport.Published(SourceKind.Zones, snapshot.Id, FetchVolume.Create(3, 100, 2048).Value), ParkingDataTestSupport.Start, clock).IsSuccess.Should().BeTrue();
		var failureCode = FailureCode.Create("ParkingBrussels.Timeout").Value;
		clock.Advance(TimeSpan.FromSeconds(2));
		run.RecordFetch(SourceFetchReport.Failed(SourceKind.Spaces, FetchVolume.None, failureCode, "  the upstream did not answer  "), ParkingDataTestSupport.Start.AddMilliseconds(1500), clock).IsSuccess.Should().BeTrue();
		run.Complete([SourceKind.Zones, SourceKind.Spaces], clock).Value.Should().Be(RunStatus.Failed);
		await SaveNewAsync(connection, run);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loaded = await new RefreshRunRepository(read).FindByIdAsync(run.Id);

		loaded.Should().NotBeNull();
		loaded.AreaCode.Value.Should().Be("bruxelles");
		loaded.Trigger.Should().Be(RunTrigger.Manual);
		loaded.Attempt.Should().Be(1);
		loaded.ScheduledForDate.Should().Be(new DateOnly(2026, 12, 2));
		loaded.Status.Should().Be(RunStatus.Failed);
		loaded.FailureCode.Should().Be(failureCode);
		loaded.Period.StartedAtUtc.Should().Be(ParkingDataTestSupport.Start.UtcDateTime);
		loaded.Period.FinishedAtUtc.Should().Be(ParkingDataTestSupport.Start.AddMilliseconds(3500).UtcDateTime);
		loaded.Version.Should().Be(run.Version);
		loaded.Fetches.Should().HaveCount(2);
		var published = loaded.Fetches.Single(fetch => fetch.Source == SourceKind.Zones);
		published.Outcome.Should().Be(StepOutcome.Published);
		(published.Requests, published.Rows, published.Bytes).Should().Be((3, 100, 2048L));
		published.SnapshotId.Should().Be(snapshot.Id);
		published.FailureCode.Should().BeNull();
		var failed = loaded.Fetches.Single(fetch => fetch.Source == SourceKind.Spaces);
		failed.Outcome.Should().Be(StepOutcome.Failed);
		failed.FailureCode.Should().Be(failureCode);
		failed.FailureMessage.Should().Be("the upstream did not answer");
		failed.SnapshotId.Should().BeNull();
		failed.Duration.Should().Be(TimeSpan.FromSeconds(2));
	}

	/// <summary>
	/// Verifies that a run that has not finished keeps an empty finishing moment.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_StillRunning_ShouldRoundTripWithoutAFinishingMoment()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var run = RefreshRun.Start(AreaCode.Region, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), new ParkingDataTestSupport.StillClock()).Value;
		await SaveNewAsync(connection, run);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var loaded = await new RefreshRunRepository(read).FindByIdAsync(run.Id);

		loaded!.Status.Should().Be(RunStatus.Running);
		loaded.Period.FinishedAtUtc.Should().BeNull();
		loaded.Fetches.Should().BeEmpty();
	}
	#endregion

	#region Listing Tests
	/// <summary>
	/// Verifies that only the runs still running are listed, with their fetches, and that they are tracked so that the caller can save a change.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListRunningAsync_WithMixedStatuses_ShouldReturnOnlyTheRunningOnesTracked()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var clock = new ParkingDataTestSupport.StillClock();
		var running = RefreshRun.Start(AreaCode.Create("bruxelles").Value, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		var failed = RefreshRun.Start(AreaCode.Create("region").Value, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		failed.Fail(FailureCode.SourceMissing, clock).IsSuccess.Should().BeTrue();
		await SaveNewAsync(connection, running);
		await SaveNewAsync(connection, failed);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var listed = await new RefreshRunRepository(read).ListRunningAsync();

		listed.Should().ContainSingle().Which.Id.Should().Be(running.Id);
		read.ChangeTracker.Entries<RefreshRun>().Should().ContainSingle();
	}
	#endregion

	#region Versioning Tests
	/// <summary>
	/// Verifies that recording a fetch and finishing a loaded run are each saved with a higher version.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_AfterEachStateChange_ShouldSaveWithAHigherVersion()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Works, 1);
		var clock = new ParkingDataTestSupport.StillClock();
		var run = RefreshRun.Start(AreaCode.Region, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		await SaveNewAsync(connection, run);
		var versions = new List<int> { run.Version };

		versions.Add(await ChangeAndSaveAsync(connection, run, loaded => loaded.RecordFetch(SourceFetchReport.Unchanged(SourceKind.Works, snapshot.Id, FetchVolume.None), ParkingDataTestSupport.Start, clock)));
		versions.Add(await ChangeAndSaveAsync(connection, run, loaded => loaded.Complete([SourceKind.Works], clock)));

		versions.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
		using var read = ParkingDataTestSupport.CreateContext(connection);
		var finished = await new RefreshRunRepository(read).FindByIdAsync(run.Id);
		finished!.Status.Should().Be(RunStatus.Succeeded);
		finished.Period.FinishedAtUtc.Should().NotBeNull();
		finished.Version.Should().Be(versions[^1]);
	}

	/// <summary>
	/// Verifies that the attempts of one day are separate runs of the same area and day.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Retry_AfterAFailedRun_ShouldBeSavedAsAnotherRun()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var clock = new ParkingDataTestSupport.StillClock();
		var first = RefreshRun.Start(AreaCode.Region, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		first.Fail(FailureCode.Create("Refresh.Timeout").Value, clock);
		var retry = first.Retry(clock).Value;
		await SaveNewAsync(connection, first);
		await SaveNewAsync(connection, retry);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var attempts = await read.Set<RefreshRun>().OrderBy(run => run.Attempt).ToListAsync();

		attempts.Select(run => (run.Attempt, run.Trigger, run.Status)).Should().Equal((1, RunTrigger.Scheduled, RunStatus.Failed), (2, RunTrigger.Retry, RunStatus.Running));
		attempts.Select(run => run.ScheduledForDate).Distinct().Should().ContainSingle();
	}
	#endregion

	#region Job Tests
	/// <summary>
	/// Verifies that the job of a run is saved, that only a running run of the same job counts as running, and that the latest run of a job is the one that started last.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Job_ShouldRoundTripAndSeparateTheRunsOfTheRegionJobs()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var clock = new ParkingDataTestSupport.StillClock();
		var daily = RefreshRun.Start(AreaCode.Region, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		daily.Fail(FailureCode.SourceMissing, clock).IsSuccess.Should().BeTrue();
		clock.Advance(TimeSpan.FromMinutes(5));
		var retry = daily.Retry(clock).Value;
		clock.Advance(TimeSpan.FromMinutes(5));
		var roadworks = RefreshRun.Start(AreaCode.Region, RefreshJob.Roadworks, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		await SaveNewAsync(connection, daily);
		await SaveNewAsync(connection, retry);
		await SaveNewAsync(connection, roadworks);

		using var read = ParkingDataTestSupport.CreateContext(connection);
		var repository = new RefreshRunRepository(read);

		(await repository.FindByIdAsync(roadworks.Id))!.Job.Should().Be(RefreshJob.Roadworks);
		(await repository.FindLatestAsync(AreaCode.Region, RefreshJob.Daily))!.Id.Should().Be(retry.Id);
		(await repository.FindLatestAsync(AreaCode.Region, RefreshJob.Roadworks))!.Id.Should().Be(roadworks.Id);
		(await repository.FindLatestAsync(AreaCode.Create("bruxelles").Value, RefreshJob.Daily)).Should().BeNull();
		(await repository.ListRunningAsync(AreaCode.Region, RefreshJob.Daily)).Should().NotBeEmpty();
		(await repository.ListRunningAsync(AreaCode.Region, RefreshJob.CityDocuments)).Should().BeEmpty();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Saves a new run.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="run">The run.</param>
	/// <returns>A task that completes when the run is saved.</returns>
	private static async Task SaveNewAsync(string connection, RefreshRun run)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new RefreshRunRepository(context).AddAsync(run).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Loads a run in a context of its own, changes it, saves it and returns the version it was saved with.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="run">The run, whose identifier says which one to load.</param>
	/// <param name="change">The change to make on the loaded run.</param>
	/// <returns>The version after the save.</returns>
	private static async Task<int> ChangeAndSaveAsync(string connection, RefreshRun run, Action<RefreshRun> change)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var loaded = (await new RefreshRunRepository(context).FindByIdAsync(run.Id).ConfigureAwait(false))!;
		change(loaded);
		await context.SaveChangesAsync().ConfigureAwait(false);
		return loaded.Version;
	}
	#endregion
}
