using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Checks the test host <see cref="PipelineHost"/> itself: a recurring job that keeps its real schedule runs during any
///              test that crosses its minute, and then fails that test at random.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class PipelineHostScheduleTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PipelineHostScheduleTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public PipelineHostScheduleTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Schedule Tests
	/// <summary>
	/// Verifies that the started host registered its recurring jobs, and none of them with a schedule that can fire.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartAsync_RecurringJobs_ShouldNeverFire()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());

		(await host.CountAsync("SELECT count(*) FROM hangfire.hash WHERE key LIKE 'recurring-job:%' AND field = 'Cron'")).Should().BeGreaterThan(5, "the areas have jobs besides the five of the host");
		(await host.CountAsync($"SELECT count(*) FROM hangfire.hash WHERE key LIKE 'recurring-job:%' AND field = 'Cron' AND value <> '{PipelineHost.NeverCron}'")).Should().Be(0);
	}
	#endregion
}
