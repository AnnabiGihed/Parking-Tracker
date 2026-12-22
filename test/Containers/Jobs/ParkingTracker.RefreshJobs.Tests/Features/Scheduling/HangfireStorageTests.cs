using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.RefreshJobs.Features.Heartbeat;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the Hangfire storage and server of the jobs host (ADR-0049, ADR-0035) on a real PostGIS database, run as
///              the role <c>pt_jobs</c>: the host installs the tables inside the schema its role owns, announces a server with two
///              workers, registers the heartbeat job in Brussels time and runs it, and a database without the schema stops the
///              host instead of starting it without jobs.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class HangfireStorageTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="HangfireStorageTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public HangfireStorageTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Storage Tests
	/// <summary>
	/// Verifies that the host installs the Hangfire tables and that the role of the host owns every one of them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_ShouldInstallTheHangfireTablesOwnedByTheJobsRole()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		(Convert.ToInt64(await harness.ScalarAsync("SELECT count(*) FROM pg_tables WHERE schemaname = 'hangfire'"), System.Globalization.CultureInfo.InvariantCulture)).Should().BeGreaterThan(0);
		(await harness.ScalarAsync("SELECT count(*) FROM pg_tables WHERE schemaname = 'hangfire' AND tableowner <> 'pt_jobs'")).Should().Be(0L);
		(Convert.ToInt64(await harness.ScalarAsync("SELECT max(version) FROM hangfire.schema"), System.Globalization.CultureInfo.InvariantCulture)).Should().BeGreaterThan(0);
	}

	/// <summary>
	/// Verifies that the host announces a Hangfire server with two workers and a fresh heartbeat.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_ShouldAnnounceTheServerWithTwoWorkers()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		var announced = await JobsHostHarness.WaitUntilAsync(
			async () => Convert.ToInt64(await harness.ScalarAsync("SELECT count(*) FROM hangfire.server WHERE id LIKE 'jobs-test:%' AND lastheartbeat > now() - interval '1 minute'").ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture) > 0,
			TimeSpan.FromSeconds(20));
		announced.Should().BeTrue();
		(await harness.ScalarAsync("SELECT data->>'WorkerCount' FROM hangfire.server WHERE id LIKE 'jobs-test:%' LIMIT 1")).Should().Be("2");
	}

	/// <summary>
	/// Verifies that the heartbeat job is registered with its schedule in Brussels time.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_ShouldRegisterTheHeartbeatInBrusselsTime()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		(await harness.ScalarAsync("SELECT value FROM hangfire.hash WHERE key = 'recurring-job:heartbeat' AND field = 'Cron'")).Should().Be("*/5 * * * *");
		(await harness.ScalarAsync("SELECT value FROM hangfire.hash WHERE key = 'recurring-job:heartbeat' AND field = 'TimeZoneId'")).Should().Be("Europe/Brussels");
	}

	/// <summary>
	/// Verifies that the storage of the host keeps the history of a finished job for 30 days.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_ShouldKeepTheJobHistoryFor30Days()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);

		await harness.StartAsync();

		harness.Host.Services.GetRequiredService<JobStorage>().JobExpirationTimeout.Should().Be(TimeSpan.FromDays(30));
	}

	/// <summary>
	/// Verifies that the heartbeat job succeeds when it is triggered.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Heartbeat_WhenTriggered_ShouldSucceed()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.StartAsync();

		harness.Host.Services.GetRequiredService<IRecurringJobManager>().Trigger(HeartbeatJob.RecurringJobId);

		var succeeded = await JobsHostHarness.WaitUntilAsync(
			async () => string.Equals(
				await harness.ScalarAsync("SELECT j.statename FROM hangfire.hash h JOIN hangfire.job j ON j.id = h.value::bigint WHERE h.key = 'recurring-job:heartbeat' AND h.field = 'LastJobId'").ConfigureAwait(false) as string,
				"Succeeded",
				StringComparison.Ordinal),
			TimeSpan.FromSeconds(30));
		succeeded.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a database without the schema stops the host: the role of the host may not create it, so roles.sql must.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_WithoutTheHangfireSchema_ShouldFailOnTheStorage()
	{
		await using var harness = await JobsHostHarness.PrepareAsync(server);
		await harness.ExecuteAsync("DROP SCHEMA hangfire CASCADE");

		var act = async () => await harness.StartAsync().ConfigureAwait(false);

		var failure = (await act.Should().ThrowAsync<Exception>()).Which;
		Flatten(failure).Should().Contain("Failed to initialize Hangfire PostgreSQL storage");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Joins the messages of an exception and its inner exceptions.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <returns>The messages, outermost first.</returns>
	private static string Flatten(Exception exception)
	{
		var messages = new List<string>();
		for (var current = exception; current is not null; current = current.InnerException)
		{
			messages.Add(current.Message);
		}

		return string.Join(" | ", messages);
	}
	#endregion
}
