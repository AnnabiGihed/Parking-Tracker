using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.RefreshJobs.Features.Availability;
using ParkingTracker.RefreshJobs.Tests.Features.Refresh;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.RefreshJobs.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the job "availability:segments" (ADR-0045 section 1) through the real host and a database under the rights of
///              <c>pt_jobs</c>: it builds one segment per street of the published zones snapshot, running it again changes nothing, a key no
///              longer produced is retired and deleted after 30 days, and the job is never retried and never runs twice at once.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AvailabilitySegmentsJobTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilitySegmentsJobTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AvailabilitySegmentsJobTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Run Tests
	/// <summary>
	/// Verifies that a run after a zones snapshot builds one enabled segment per street and that a second run leaves the table as it was.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_AfterAZonesSnapshot_ShouldBuildOneSegmentPerStreetAndChangeNothingTheSecondTime()
	{
		await using var host = await PublishedBruxellesAsync();
		(await host.CountAsync("SELECT count(*) FROM availability_segments")).Should().Be(0);

		await RunAsync(host);
		var keys = await host.Harness.ScalarAsync("SELECT string_agg(segment_key, ',' ORDER BY segment_key) FROM availability_segments");
		await RunAsync(host);

		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE enabled AND retired_on IS NULL AND area_code = 'bruxelles'")).Should().Be(3);
		(await host.CountAsync("SELECT count(DISTINCT french_street) FROM availability_segments")).Should().Be(3);
		(await host.Harness.ScalarAsync("SELECT string_agg(segment_key, ',' ORDER BY segment_key) FROM availability_segments")).Should().Be(keys);
	}

	/// <summary>
	/// Verifies that a street that left the zones snapshot is retired with today's date, kept for 30 days and then deleted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_AfterAStreetLeftTheSnapshot_ShouldRetireItAndDeleteItAfterThirtyDays()
	{
		var upstream = new RecordedUpstreamHandler().WithRegion().WithBruxelles();
		await using var host = await PipelineHost.StartAsync(server, upstream);
		_ = await host.RunRegionAsync();
		_ = await host.RunBruxellesAsync();
		await RunAsync(host);
		_ = upstream.Forget("zones")
			.Page("zones", 0, UpstreamFixtures.Collection(UpstreamFixtures.Zone("1"), UpstreamFixtures.Zone("2")))
			.Page("zones", 2, UpstreamFixtures.Collection(UpstreamFixtures.Zone("4")));
		_ = await host.RunBruxellesAsync();

		await RunAsync(host);

		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE retired_on = current_date AND french_street = 'Rue 3'")).Should().Be(1);
		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE retired_on IS NULL")).Should().Be(3);
		await host.Harness.ExecuteAsync("UPDATE availability_segments SET retired_on = current_date - 31 WHERE french_street = 'Rue 3'");

		await RunAsync(host);

		(await host.CountAsync("SELECT count(*) FROM availability_segments")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE french_street = 'Rue 3'")).Should().Be(0);
	}

	/// <summary>
	/// Verifies that without any published zones snapshot the job builds nothing and keeps the segments it has.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_WithoutAZonesSnapshot_ShouldBuildNothing()
	{
		await using var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion());
		_ = await host.RunRegionAsync();
		await StoreSegmentAsync(host, "ixelles");

		await RunAsync(host);

		(await host.CountAsync("SELECT count(*) FROM availability_segments")).Should().Be(1, "the stored segment survives a run without a snapshot");
		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE retired_on IS NULL")).Should().Be(1);
	}

	/// <summary>
	/// Verifies that a run for one area builds that area, and for an area without a zones snapshot builds nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_ForOneArea_ShouldBuildOnlyThatArea()
	{
		await using var host = await PublishedBruxellesAsync();
		await StoreSegmentAsync(host, "ixelles");

		await RunAsync(host, "ixelles");
		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE area_code = 'bruxelles'")).Should().Be(0, "ixelles has no zones snapshot, so the run builds nothing");
		await RunAsync(host, "bruxelles");

		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE area_code = 'bruxelles'")).Should().Be(3);
		(await host.CountAsync("SELECT count(*) FROM availability_segments WHERE area_code = 'ixelles' AND retired_on IS NULL")).Should().Be(1, "the other area is left alone");
	}

	/// <summary>
	/// Verifies that two runs at the same moment, which Hangfire would serialise but a direct call does not, both succeed and leave
	/// one row per segment.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_TwiceAtTheSameTime_ShouldBothSucceedAndLeaveOneRowPerSegment()
	{
		await using var host = await PublishedBruxellesAsync();

		await Task.WhenAll(RunAsync(host), RunAsync(host));

		(await host.CountAsync("SELECT count(*) FROM availability_segments")).Should().Be(3);
	}
	#endregion

	#region Attribute Tests
	/// <summary>
	/// Verifies that the job is never retried and holds the concurrency lock, as the next day is the retry.
	/// </summary>
	[Fact]
	public void Job_ShouldNeverRetryAndRunOneAtATime()
	{
		var attributes = typeof(AvailabilitySegmentsJob).CustomAttributes.ToList();

		attributes.Single(data => string.Equals(data.AttributeType.Name, nameof(AutomaticRetryAttribute), StringComparison.Ordinal)).NamedArguments
			.Single(argument => string.Equals(argument.MemberName, nameof(AutomaticRetryAttribute.Attempts), StringComparison.Ordinal)).TypedValue.Value.Should().Be(0);
		attributes.Single(data => string.Equals(data.AttributeType.Name, nameof(DisableConcurrentExecutionAttribute), StringComparison.Ordinal)).ConstructorArguments
			.Single().Value.Should().Be(AvailabilitySegmentsJob.LockWaitSeconds);
		AvailabilitySegmentsJob.LockWaitSeconds.Should().BeGreaterThan(60, "a rebuild queued by a publication waits for its turn when many areas publish together");
		AvailabilitySegmentsJob.RecurringJobId.Should().Be("availability:segments");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts the host and publishes the zones of the City of Brussels.
	/// </summary>
	/// <returns>The host.</returns>
	private async Task<PipelineHost> PublishedBruxellesAsync()
	{
		var host = await PipelineHost.StartAsync(server, new RecordedUpstreamHandler().WithRegion().WithBruxelles()).ConfigureAwait(false);
		_ = await host.RunRegionAsync().ConfigureAwait(false);
		_ = await host.RunBruxellesAsync().ConfigureAwait(false);
		return host;
	}

	/// <summary>
	/// Stores a segment of an area as an earlier rebuild would have left it.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="areaCode">The area of the segment.</param>
	/// <returns>A task that completes when the row is stored.</returns>
	private static Task StoreSegmentAsync(PipelineHost host, string areaCode)
	{
		return host.Harness.ExecuteAsync($"INSERT INTO availability_segments (segment_key, area_code, french_street, dutch_street, geometry, enabled) VALUES ('00000000000000ff', '{areaCode}', 'Rue Faider', 'Rue Faider', ST_GeomFromText('MULTIPOLYGON(((0 0, 10 0, 10 10, 0 0)))', 3857), true)"); // not-user-text: SQL
	}

	/// <summary>
	/// Runs the job in a scope of the host.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="areaCode">The one area to rebuild, or <see langword="null"/> for every area.</param>
	/// <returns>A task that completes when the job ended.</returns>
	private static async Task RunAsync(PipelineHost host, string? areaCode = null)
	{
		using var scope = host.Services.CreateScope();
		await scope.ServiceProvider.GetRequiredService<AvailabilitySegmentsJob>().RunAsync(areaCode, CancellationToken.None).ConfigureAwait(false);
	}
	#endregion
}
