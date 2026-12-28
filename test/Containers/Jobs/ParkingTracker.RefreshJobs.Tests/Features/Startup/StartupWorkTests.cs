using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Startup;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Domain.Repositories;

namespace ParkingTracker.RefreshJobs.Tests.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the start-up work of the jobs host (architecture 5.6) on a real PostGIS database, run as the role
///              <c>pt_jobs</c>: a run left running becomes abandoned, the pilot areas are seeded with their schedules by the host
///              actor, a second start neither duplicates an area nor overwrites a changed schedule, and a host that cannot sign in
///              fails to start and changes nothing.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class StartupWorkTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StartupWorkTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public StartupWorkTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Abandon Tests
	/// <summary>
	/// Verifies that a run left running is abandoned at start-up and a finished run is left as it was.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithARunLeftRunning_ShouldMarkItAbandonedBeforeHangfireStarts()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
		var running = RefreshRun.Start(AreaCode.Create("bruxelles").Value, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		var finished = RefreshRun.Start(AreaCode.Create("region").Value, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
		finished.Fail(FailureCode.SourceMissing, clock).IsSuccess.Should().BeTrue();
		using (var owner = harness.CreateOwnerServices())
		{
			await owner.GetRequiredService<IRefreshRunRepository>().AddAsync(running);
			await owner.GetRequiredService<IRefreshRunRepository>().AddAsync(finished);
			(await owner.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess.Should().BeTrue();
		}

		await harness.StartAsync();

		using var read = harness.CreateOwnerServices();
		var repository = read.GetRequiredService<IRefreshRunRepository>();
		var abandoned = (await repository.FindByIdAsync(running.Id))!;
		abandoned.Status.Should().Be(RunStatus.Abandoned);
		abandoned.Period.FinishedAtUtc.Should().NotBeNull();
		abandoned.FailureCode.Should().Be(FailureCode.Abandoned);
		var untouched = (await repository.FindByIdAsync(finished.Id))!;
		untouched.Status.Should().Be(RunStatus.Failed);
		untouched.FailureCode.Should().Be(FailureCode.SourceMissing);
	}
	#endregion

	#region Seed Tests
	/// <summary>
	/// Verifies that an empty database gets every seeded area with its schedules, stamped with the actor of the host.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_OnAnEmptyDatabase_ShouldSeedEveryAreaWithItsSchedules()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM coverage_areas")).Should().Be(20L);
		(await harness.ScalarAsync("SELECT \"Audit_CreatedBy\" FROM coverage_areas WHERE \"Code\" = 'region'")).Should().Be(JobsCurrentUser.Actor);
		using var read = harness.CreateOwnerServices();
		var areas = read.GetRequiredService<ICoverageAreaRepository>();
		var region = (await areas.FindByCodeAsync(AreaCode.Region))!;
		region.Kind.Should().Be(AreaKind.Region);
		region.Schedules.Keys.Should().BeEquivalentTo([RefreshJob.Daily, RefreshJob.Roadworks, RefreshJob.CitySectors, RefreshJob.VehicleModels]);
		var city = (await areas.FindByCodeAsync(AreaCode.Create("bruxelles").Value))!;
		city.Schedules.Keys.Should().BeEquivalentTo([RefreshJob.Daily, RefreshJob.CityDocuments]);
		foreach (var seed in SeededCoverageAreas.All)
		{
			var stored = (await areas.FindByCodeAsync(AreaCode.Create(seed.Code).Value))!;
			stored.Kind.Should().Be(seed.Kind, seed.Code);
			stored.Schedules.Should().BeEquivalentTo(seed.Schedules, seed.Code);
		}
	}

	/// <summary>
	/// Verifies that a second start does not duplicate an area and does not overwrite a schedule that was changed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_Twice_ShouldNotDuplicateAreasNorOverwriteAChangedSchedule()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.StartAsync();
		await harness.StopAsync();
		using (var owner = harness.CreateOwnerServices())
		{
			var city = (await owner.GetRequiredService<ICoverageAreaRepository>().FindByCodeAsync(AreaCode.Create("bruxelles").Value))!;
			city.ChangeSchedule(RefreshJob.Daily, RefreshSchedule.Create("0 4 * * *", enabled: true).Value, DateTimeOffset.UtcNow).IsSuccess.Should().BeTrue();
			(await owner.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess.Should().BeTrue();
		}

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM coverage_areas")).Should().Be(20L);
		using var read = harness.CreateOwnerServices();
		var kept = (await read.GetRequiredService<ICoverageAreaRepository>().FindByCodeAsync(AreaCode.Create("bruxelles").Value))!;
		kept.Schedules[RefreshJob.Daily].CronExpression.Should().Be("0 4 * * *");
	}
	#endregion

	#region Reference Data Tests
	/// <summary>
	/// Verifies that a start on an empty database publishes the five reference data sets on the region, with the counts of the seed
	/// files, and that the jobs role can read the City sectors it needs to list the City documents.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_OnAnEmptyDatabase_ShouldSeedTheReferenceData()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(5L);
		(await harness.ScalarAsync("SELECT count(*) FROM reference_municipalities")).Should().Be(19L);
		(await harness.ScalarAsync("SELECT count(*) FROM reference_city_sectors")).Should().Be(10L);
		(await harness.ScalarAsync("SELECT count(*) FROM reference_tolerance_sectors")).Should().Be(1L);
		(await harness.ScalarAsync("SELECT count(*) FROM reference_vehicle_makes")).Should().Be(ReferenceSeedReader.ReadVehicleMakes().Count);
		(await harness.ScalarAsync("SELECT count(*) FROM reference_lez_rules")).Should().Be(ReferenceSeedReader.ReadLowEmissionZoneRules().Count);
		(await harness.ScalarAsync("SELECT count(*) FROM refresh_runs")).Should().Be(0L);
	}

	/// <summary>
	/// Verifies that a second start publishes nothing again: the seed is idempotent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_Twice_ShouldNotSeedTheReferenceDataAgain()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.StartAsync();
		await harness.StopAsync();

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" IN ('Municipalities', 'CitySectors', 'ToleranceSectors', 'VehicleMakes', 'LowEmissionZoneRules')")).Should().Be(5L);
		(await harness.ScalarAsync("SELECT count(*) FROM reference_city_sectors")).Should().Be(10L);
	}

	/// <summary>
	/// Verifies that the seed never overwrites a newer set: when the City sectors are already published, a start leaves their rows and
	/// snapshot as they are and seeds only what is missing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithTheCitySectorsAlreadyPublished_ShouldKeepThemAndSeedTheRest()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.StartAsync();
		await harness.StopAsync();
		await harness.ExecuteAsync("DELETE FROM published_datasets WHERE \"Source\" = 'Municipalities'");
		await harness.ExecuteAsync("DELETE FROM dataset_snapshots WHERE \"Source\" = 'Municipalities'");
		await harness.ExecuteAsync("UPDATE reference_city_sectors SET \"Name\" = 'Edited by a newer set'");

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM reference_municipalities")).Should().Be(19L);
		(await harness.ScalarAsync("SELECT count(*) FROM reference_city_sectors WHERE \"Name\" = 'Edited by a newer set'")).Should().Be(10L);
		(await harness.ScalarAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'CitySectors'")).Should().Be(1L);
	}

	/// <summary>
	/// Verifies that the vehicle makes, which only their seed file authors, are published again when the file differs from the published
	/// content, and that a start with the same file adds no snapshot.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithAChangedVehicleMakesSeed_ShouldPublishTheMakesAgain()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.StartAsync();
		await harness.StopAsync();
		await harness.StartAsync();
		await harness.StopAsync();
		(await harness.ScalarAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'VehicleMakes'")).Should().Be(1L, "an equal seed file only moves the verification forward");
		await harness.ExecuteAsync($"UPDATE published_datasets SET \"ContentHash\" = '{new string('0', 64)}' WHERE \"Source\" = 'VehicleMakes'");

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM dataset_snapshots WHERE \"Source\" = 'VehicleMakes'")).Should().Be(2L);
		(await harness.ScalarAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'VehicleMakes' AND \"ContentHash\" <> '" + new string('0', 64) + "'")).Should().Be(1L);
	}

	/// <summary>
	/// Verifies that a changed vehicle makes seed the publication guard refuses, here because the published dataset counts far more
	/// rows, leaves the published makes in use and does not stop the start of the jobs host.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithAVehicleMakesSeedTheGuardRefuses_ShouldKeepThePublishedMakesAndStart()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.StartAsync();
		await harness.StopAsync();
		await harness.ExecuteAsync($"UPDATE published_datasets SET \"ContentHash\" = '{new string('0', 64)}', \"RowCount\" = 1000 WHERE \"Source\" = 'VehicleMakes'");

		var start = harness.StartAsync;

		await start.Should().NotThrowAsync();
		(await harness.ScalarAsync("SELECT count(*) FROM published_datasets WHERE \"Source\" = 'VehicleMakes' AND \"ContentHash\" = '" + new string('0', 64) + "'")).Should().Be(1L);
	}
	#endregion

	#region Car Models Tests
	/// <summary>
	/// Verifies that a start of a database with no published car models queues one run of the car models job when the first run is switched on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithNoCarModelsPublished_ShouldQueueTheFirstRun()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server, QueueFirstRunWithoutServer);

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job WHERE \"invocationdata\"::text LIKE '%VehicleModelsRefreshJob%' AND \"statename\" = 'Enqueued'")).Should().Be(1L);
	}

	/// <summary>
	/// Verifies that a start of a database with published car models queues no run, so the first run is queued only until models exist.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithCarModelsPublished_ShouldQueueNoRun()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server, QueueFirstRunWithoutServer);
		await harness.StartAsync();
		await harness.StopAsync();
		await harness.ExecuteAsync("DELETE FROM hangfire.job");
		await harness.ExecuteAsync("UPDATE published_datasets SET \"Source\" = 'VehicleModels' WHERE \"Source\" = 'VehicleMakes'");

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job WHERE \"invocationdata\"::text LIKE '%VehicleModelsRefreshJob%'")).Should().Be(0L);
	}

	/// <summary>
	/// Verifies that a start with the first run switched off, as the tests of the other jobs have it, queues no run of the car models job.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithTheFirstRunSwitchedOff_ShouldQueueNoRun()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server, HangfireServerRemoval.Remove);

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job WHERE \"invocationdata\"::text LIKE '%VehicleModelsRefreshJob%'")).Should().Be(0L);
	}
	#endregion

	#region Availability Segment Tests
	/// <summary>
	/// Verifies that a start with no stored segment queues one full rebuild of the availability segments.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithAnEmptySegmentTable_ShouldQueueTheFirstRebuild()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server, HangfireServerRemoval.Remove);

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job WHERE \"invocationdata\"::text LIKE '%AvailabilitySegmentsJob%'")).Should().Be(1L);
		(await harness.ScalarAsync("SELECT \"statename\" FROM hangfire.job WHERE \"invocationdata\"::text LIKE '%AvailabilitySegmentsJob%'")).Should().Be("Enqueued");
	}

	/// <summary>
	/// Verifies that a start after segments are stored queues no rebuild, so the first rebuild is queued only once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithAStoredSegment_ShouldQueueNoRebuild()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server, HangfireServerRemoval.Remove);
		await harness.StartAsync();
		await harness.StopAsync();
		await harness.ExecuteAsync("DELETE FROM hangfire.job");
		await harness.ExecuteAsync("INSERT INTO availability_segments (segment_key, area_code, french_street, dutch_street, geometry, enabled) VALUES ('0000000000000001', 'ixelles', 'Rue Faider', 'Rue Faider', ST_GeomFromText('MULTIPOLYGON(((0 0, 10 0, 10 10, 0 0)))', 3857), true)");

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT count(*) FROM hangfire.job WHERE \"invocationdata\"::text LIKE '%AvailabilitySegmentsJob%'")).Should().Be(0L);
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that a host given the role that cannot sign in (the shadow role) fails to start and leaves the database as it was. The test server accepts any password, so the role, not a wrong password, makes the sign-in fail.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithARoleThatCannotSignIn_ShouldFail()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(
			server,
			connectionOf: database => new NpgsqlConnectionStringBuilder(database.JobsConnectionString) { Username = PostgisServer.ShadowRole }.ConnectionString);

		var act = async () => await harness.StartAsync().ConfigureAwait(false);

		_ = await act.Should().ThrowAsync<Exception>();
		(await harness.ScalarAsync("SELECT count(*) FROM coverage_areas")).Should().Be(0L);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Switches the first run of the car models job on and takes the Hangfire server out, so the job stays in the queue and never reaches the register.
	/// </summary>
	/// <param name="services">The services of the jobs host.</param>
	private static void QueueFirstRunWithoutServer(IServiceCollection services)
	{
		HangfireServerRemoval.Remove(services);
		_ = services.PostConfigure<RefreshJobsOptions>(options => options.Rdw.QueueFirstRun = true);
	}
	#endregion
}
