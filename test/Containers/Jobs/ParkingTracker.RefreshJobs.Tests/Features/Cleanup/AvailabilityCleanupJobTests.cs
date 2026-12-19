using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.RefreshJobs.Features.Cleanup;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Cleanup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the job "cleanup:availability" (ADR-0045 section 5) through the real host and a database under the rights of
///              <c>pt_jobs</c>: counters older than 24 hours and daily totals older than 30 days are deleted, newer ones stay, and the
///              job is never retried.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AvailabilityCleanupJobTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityCleanupJobTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AvailabilityCleanupJobTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Run Tests
	/// <summary>
	/// Verifies that the run deletes the counters that started more than 24 hours ago and the totals of days more than 30 days back, and keeps the rest.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_ShouldDeleteCountersOlderThan24HoursAndTotalsOlderThan30Days()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		await host.Harness.ExecuteAsync("INSERT INTO availability_counts (segment_key, bucket_start, parked, \"left\") VALUES ('old', now() - interval '25 hours', 0, 1), ('recent', now() - interval '23 hours', 0, 1), ('fresh', now(), 1, 0)");
		await host.Harness.ExecuteAsync("INSERT INTO availability_daily_totals (day, events_received, events_counted, segments_published) VALUES (current_date - 32, 1, 1, 1), (current_date - 29, 1, 1, 1), (current_date, 1, 1, 1)");

		using (var scope = host.Services.CreateScope())
		{
			await scope.ServiceProvider.GetRequiredService<AvailabilityCleanupJob>().RunAsync(CancellationToken.None);
		}

		(await host.CountAsync("SELECT count(*) FROM availability_counts")).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM availability_counts WHERE segment_key = 'old'")).Should().Be(0);
		(await host.CountAsync("SELECT count(*) FROM availability_daily_totals")).Should().Be(2);
		(await host.CountAsync("SELECT count(*) FROM availability_daily_totals WHERE day = current_date - 32")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that the job is never retried, as the next hour is the retry, and has the identifier the synchronizer registers.
	/// </summary>
	[Fact]
	public void Job_ShouldNeverRetry()
	{
		var retry = typeof(AvailabilityCleanupJob).CustomAttributes.Single(data => string.Equals(data.AttributeType.Name, nameof(AutomaticRetryAttribute), StringComparison.Ordinal));

		retry.NamedArguments.Single(argument => string.Equals(argument.MemberName, nameof(AutomaticRetryAttribute.Attempts), StringComparison.Ordinal)).TypedValue.Value.Should().Be(0);
		AvailabilityCleanupJob.RecurringJobId.Should().Be("cleanup:availability");
	}
	#endregion
}
