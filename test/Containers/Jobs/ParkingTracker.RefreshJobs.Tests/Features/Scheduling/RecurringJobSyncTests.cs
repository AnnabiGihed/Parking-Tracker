using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.RefreshJobs.Features.Scheduling;
using ParkingTracker.RefreshJobs.Features.Startup;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the synchronization of the recurring jobs with the schedules of the coverage areas (architecture 5.6) on a real
///              database, run as <c>pt_jobs</c>: the region, roadworks, the 19 municipalities, cleanup and heartbeat jobs are registered in Brussels time with
///              the cron of their area, a disabled schedule removes its job, a job the host does not know is removed, the daily job of the City of
///              Brussels is registered from its schedule, and its City documents job is not registered yet.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RecurringJobSyncTests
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
	/// Initializes a new instance of the <see cref="RecurringJobSyncTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RecurringJobSyncTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Synchronization Tests
	/// <summary>
	/// Verifies that the host registers exactly the 26 recurring jobs in Brussels time with the cron of the area schedules.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_ShouldRegisterEveryAreaCityDocumentsCleanupAndHeartbeatInBrusselsTime()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		(await Registered(harness)).Should().BeEquivalentTo(WithOtherMunicipalities("refresh:region", "refresh:roadworks", "refresh:city-sectors", "refresh:vehicle-models", "refresh:bruxelles", "check:city-documents", "cleanup:snapshots", "cleanup:availability", "cleanup:occupied-spaces", "availability:segments", "heartbeat"));
		(await FieldAsync(harness, "check:city-documents", "Cron")).Should().Be("20 6 1 * *", "the City's website gets few requests");
		(await FieldAsync(harness, "refresh:city-sectors", "Cron")).Should().Be("30 4 1 * *", "before the check, so a changed document meets rebuilt sectors");
		(await FieldAsync(harness, "refresh:bruxelles", "Cron")).Should().Be("45 2 * * *");
		(await FieldAsync(harness, "refresh:region", "Cron")).Should().Be("30 2 * * *");
		(await FieldAsync(harness, "refresh:roadworks", "Cron")).Should().Be("10 * * * *");
		(await FieldAsync(harness, "refresh:vehicle-models", "Cron")).Should().Be("15 6 1 * *");
		(await FieldAsync(harness, "cleanup:snapshots", "Cron")).Should().Be("10 5 * * *");
		(await FieldAsync(harness, "availability:segments", "Cron")).Should().Be("40 4 * * *", "after the last daily refresh of a municipality");
		(await FieldAsync(harness, "cleanup:availability", "Cron")).Should().Be("25 * * * *", "every hour, so a count never outlives 24 hours by much");
		(await FieldAsync(harness, "cleanup:occupied-spaces", "Cron")).Should().Be("5 * * * *", "claims end on a whole hour, so one goes minutes after its end");
		foreach (var seed in SeededCoverageAreas.All.Where(seed => seed.Code is not ("region" or "bruxelles")))
		{
			(await FieldAsync(harness, $"refresh:{seed.Code}", "Cron")).Should().Be(seed.Schedules[RefreshJob.Daily].CronExpression, seed.Code);
		}

		foreach (var id in await Registered(harness))
		{
			(await FieldAsync(harness, id, "TimeZoneId")).Should().Be("Europe/Brussels");
		}
	}

	/// <summary>
	/// Verifies that a schedule that is disabled removes its job at the next synchronization.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithADisabledSchedule_ShouldRemoveItsJob()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await StartAndDrainOutboxAsync(harness);
		await harness.ExecuteAsync("UPDATE coverage_areas SET \"Schedules\" = jsonb_set(\"Schedules\", '{Roadworks,Enabled}', 'false') WHERE \"Code\" = 'region'");

		_ = await harness.Host.Services.GetRequiredService<RecurringJobSynchronizer>().SynchronizeAsync(CancellationToken.None);

		(await Registered(harness)).Should().BeEquivalentTo(WithOtherMunicipalities("refresh:region", "refresh:city-sectors", "refresh:vehicle-models", "refresh:bruxelles", "check:city-documents", "cleanup:snapshots", "cleanup:availability", "cleanup:occupied-spaces", "availability:segments", "heartbeat"));
	}

	/// <summary>
	/// Verifies that one stored cron expression Hangfire refuses is skipped: the synchronization does not throw, the other jobs are registered, and the
	/// job of the bad row keeps the registration it had.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Synchronize_WithAStoredCronHangfireRefuses_ShouldSkipThatRowAndKeepTheOthers()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await StartAndDrainOutboxAsync(harness);
		await harness.ExecuteAsync("UPDATE coverage_areas SET \"Schedules\" = jsonb_set(jsonb_set(\"Schedules\", '{Roadworks,Cron}', '\"99 * * * *\"'), '{Daily,Cron}', '\"15 3 * * *\"') WHERE \"Code\" = 'region'");

		var act = () => harness.Host.Services.GetRequiredService<RecurringJobSynchronizer>().SynchronizeAsync(CancellationToken.None);

		_ = await act.Should().NotThrowAsync();
		(await Registered(harness)).Should().BeEquivalentTo(WithOtherMunicipalities("refresh:region", "refresh:roadworks", "refresh:city-sectors", "refresh:vehicle-models", "refresh:bruxelles", "check:city-documents", "cleanup:snapshots", "cleanup:availability", "cleanup:occupied-spaces", "availability:segments", "heartbeat"));
		(await FieldAsync(harness, "refresh:region", "Cron")).Should().Be("15 3 * * *");
		(await FieldAsync(harness, "refresh:roadworks", "Cron")).Should().Be("10 * * * *");
	}

	/// <summary>
	/// Verifies that a recurring job the host does not know is removed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_ShouldRemoveUnknownRecurringJobs()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await StartAndDrainOutboxAsync(harness);
		harness.Host.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate("stale:job", () => Console.Write(string.Empty), "0 0 1 1 *");
		(await Registered(harness)).Should().Contain("stale:job");

		_ = await harness.Host.Services.GetRequiredService<RecurringJobSynchronizer>().SynchronizeAsync(CancellationToken.None);

		(await Registered(harness)).Should().NotContain("stale:job");
	}

	/// <summary>
	/// Verifies that the City documents check of the City of Brussels is registered, and only that one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_ShouldRegisterTheCityDocumentsCheckOnce()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		(await Registered(harness)).Where(id => id.Contains("document", StringComparison.Ordinal)).Should().Equal("check:city-documents");
		(await Registered(harness)).Should().HaveCount(29);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds the recurring jobs of the 18 municipalities that are neither the region nor Bruxelles to the expected identifiers.
	/// </summary>
	/// <param name="identifiers">The identifiers expected besides those.</param>
	/// <returns>All the expected identifiers.</returns>
	private static string[] WithOtherMunicipalities(params string[] identifiers)
	{
		return identifiers
			.Concat(SeededCoverageAreas.All
				.Where(seed => seed.Code is not ("region" or "bruxelles"))
				.Select(seed => $"refresh:{seed.Code}"))
			.ToArray();
	}

	/// <summary>
	/// Starts the host and waits until the events of the start-up seeding are handled. Seeding the areas writes schedule-changed events whose
	/// handler synchronizes again; one that still runs could undo what a test changes next.
	/// </summary>
	/// <param name="harness">The harness of the host.</param>
	/// <returns>A task that completes when the host has started and no event is left.</returns>
	private static async Task StartAndDrainOutboxAsync(JobsHostHarness harness)
	{
		await harness.StartAsync().ConfigureAwait(false);
		(await JobsHostHarness.WaitUntilAsync(() => IsOutboxDrainedAsync(harness), OutboxTimeout).ConfigureAwait(false)).Should().BeTrue("the events of the start-up seeding must be handled first");
	}

	/// <summary>
	/// Tells whether the outbox drain has handled every event in the outbox.
	/// </summary>
	/// <param name="harness">The harness of the host.</param>
	/// <returns><see langword="true"/> when no event is left unprocessed.</returns>
	private static async Task<bool> IsOutboxDrainedAsync(JobsHostHarness harness)
	{
		var left = await harness.ScalarAsync("SELECT count(*) FROM \"OutboxMessages\" WHERE NOT \"Processed\"").ConfigureAwait(false);
		return Convert.ToInt64(left, System.Globalization.CultureInfo.InvariantCulture) == 0;
	}

	/// <summary>
	/// Lists the identifiers of the recurring jobs in the storage.
	/// </summary>
	/// <param name="harness">The harness of the host.</param>
	/// <returns>The identifiers.</returns>
	private static async Task<IReadOnlyList<string>> Registered(JobsHostHarness harness)
	{
		var names = new List<string>();
		var count = Convert.ToInt32(await harness.ScalarAsync("SELECT count(*) FROM hangfire.\"set\" WHERE \"key\" = 'recurring-jobs'").ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);
		for (var index = 0; index < count; index++)
		{
			var value = await harness.ScalarAsync($"SELECT \"value\" FROM hangfire.\"set\" WHERE \"key\" = 'recurring-jobs' ORDER BY \"value\" OFFSET {index} LIMIT 1").ConfigureAwait(false);
			names.Add(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!);
		}

		return names;
	}

	/// <summary>
	/// Reads a field of the hash of a recurring job.
	/// </summary>
	/// <param name="harness">The harness of the host.</param>
	/// <param name="id">The identifier of the job.</param>
	/// <param name="field">The field.</param>
	/// <returns>The value.</returns>
	private static async Task<string?> FieldAsync(JobsHostHarness harness, string id, string field)
	{
		var value = await harness.ScalarAsync($"SELECT \"value\" FROM hangfire.hash WHERE \"key\" = 'recurring-job:{id}' AND field = '{field}'").ConfigureAwait(false);
		return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
	}
	#endregion
}
