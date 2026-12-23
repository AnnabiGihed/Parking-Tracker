using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.RefreshJobs.Features.Cleanup;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Cleanup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the job "cleanup:occupied-spaces" (ADR-0054) through the real host and a database under the rights of
///              <c>pt_jobs</c>: spaces whose end has passed are deleted, the others stay, and the job is never retried.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class OccupiedSpacesCleanupJobTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpacesCleanupJobTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public OccupiedSpacesCleanupJobTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Run Tests
	/// <summary>
	/// Verifies that the run deletes only the spaces whose end has passed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_ShouldDeleteOnlyTheSpacesThatEnded()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler());
		await host.Harness.ExecuteAsync("INSERT INTO occupied_spaces (claim_id, position, expires_at) VALUES (gen_random_uuid(), ST_SetSRID(ST_MakePoint(1, 1), 3857), now() - interval '1 minute'), (gen_random_uuid(), ST_SetSRID(ST_MakePoint(2, 2), 3857), now() + interval '1 hour')");

		using (var scope = host.Services.CreateScope())
		{
			await scope.ServiceProvider.GetRequiredService<OccupiedSpacesCleanupJob>().RunAsync(CancellationToken.None);
		}

		(await host.CountAsync("SELECT count(*) FROM occupied_spaces")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM occupied_spaces WHERE expires_at > now()")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that the job is never retried, as the next hour is the retry, and has the identifier the synchronizer registers.
	/// </summary>
	[Fact]
	public void Job_ShouldNeverRetry()
	{
		var retry = typeof(OccupiedSpacesCleanupJob).CustomAttributes.Single(data => string.Equals(data.AttributeType.Name, nameof(AutomaticRetryAttribute), StringComparison.Ordinal));

		retry.NamedArguments.Single(argument => string.Equals(argument.MemberName, nameof(AutomaticRetryAttribute.Attempts), StringComparison.Ordinal)).TypedValue.Value.Should().Be(0);
		OccupiedSpacesCleanupJob.RecurringJobId.Should().Be("cleanup:occupied-spaces");
	}
	#endregion
}
