using ParkingTracker.RefreshJobs.Features.Hosting;

namespace ParkingTracker.RefreshJobs.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="RefreshJobsOptionsValidator"/>: the defaults are accepted, and each rule refuses a value
///              just outside its limit and names the key.
/// </summary>
public sealed class RefreshJobsOptionsValidatorTests
{
	#region Validate Tests
	/// <summary>
	/// Verifies that the defaults are accepted.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefaults_ShouldSucceed()
	{
		new RefreshJobsOptionsValidator().Validate(null, new RefreshJobsOptions()).Succeeded.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a value just outside a limit is refused with a message that names the key.
	/// </summary>
	/// <param name="key">The key that must be named.</param>
	/// <param name="change">Moves one value outside its limit.</param>
	[Theory]
	[MemberData(nameof(RefusedValues))]
	public void Validate_WithAValueOutsideItsLimit_ShouldFailNamingTheKey(string key, Action<RefreshJobsOptions> change)
	{
		var options = new RefreshJobsOptions();
		change(options);

		var result = new RefreshJobsOptionsValidator().Validate(null, options);

		result.Failed.Should().BeTrue();
		result.FailureMessage.Should().Contain(key);
	}

	/// <summary>
	/// Verifies that the values on the limits are accepted.
	/// </summary>
	/// <param name="change">Moves one value to its limit.</param>
	[Theory]
	[MemberData(nameof(AcceptedValues))]
	public void Validate_WithAValueOnItsLimit_ShouldSucceed(Action<RefreshJobsOptions> change)
	{
		var options = new RefreshJobsOptions();
		change(options);

		new RefreshJobsOptionsValidator().Validate(null, options).Succeeded.Should().BeTrue();
	}
	#endregion

	#region Test Data
	/// <summary>
	/// Gets the values just outside their limits.
	/// </summary>
	public static TheoryData<string, Action<RefreshJobsOptions>> RefusedValues => new()
	{
		{ "ServerName", options => options.ServerName = "Jobs-Upper" },
		{ "ServerName", options => options.ServerName = "-jobs" },
		{ "ServerName", options => options.ServerName = new string('a', 64) },
		{ "WorkerCount", options => options.WorkerCount = 0 },
		{ "WorkerCount", options => options.WorkerCount = 5 },
		{ "HeartbeatCron", options => options.HeartbeatCron = "every five minutes" },
		{ "CleanupCron", options => options.CleanupCron = "daily at five" },
		{ "AvailabilitySegmentsCron", options => options.AvailabilitySegmentsCron = "after the refresh" },
		{ "AvailabilityCleanupCron", options => options.AvailabilityCleanupCron = "every hour" },
		{ "OccupiedSpacesCleanupCron", options => options.OccupiedSpacesCleanupCron = "every hour" },
		{ "StuckRunAfter", options => options.StuckRunAfter = TimeSpan.FromMinutes(9) },
		{ "StuckRunAfter", options => options.StuckRunAfter = TimeSpan.FromHours(25) },
		{ "Upstream:PageSize", options => options.Upstream.PageSize = 0 },
		{ "Upstream:PageSize", options => options.Upstream.PageSize = 5001 },
		{ "Upstream:MaxPages", options => options.Upstream.MaxPages = 0 },
		{ "Upstream:MaxPages", options => options.Upstream.MaxPages = 201 },
		{ "Upstream:MaxResponseBytes", options => options.Upstream.MaxResponseBytes = 1_048_575 },
		{ "Upstream:MaxResponseBytes", options => options.Upstream.MaxResponseBytes = 67_108_865 },
		{ "Upstream:MaxConcurrentRequestsPerHost", options => options.Upstream.MaxConcurrentRequestsPerHost = 0 },
		{ "Upstream:MaxConcurrentRequestsPerHost", options => options.Upstream.MaxConcurrentRequestsPerHost = 5 },
		{ "Upstream:TileSpanDegrees", options => options.Upstream.TileSpanDegrees = 0.25 },
		{ "Upstream:TileSpanDegrees", options => options.Upstream.TileSpanDegrees = double.NaN },
		{ "Upstream is not configured", options => options.Upstream = null! },
		{ "HangfirePoolSize", options => options.HangfirePoolSize = 1 },
		{ "HangfirePoolSize", options => options.HangfirePoolSize = 11 },
		{ "Outbox:PollingInterval", options => options.Outbox.PollingInterval = TimeSpan.FromMilliseconds(999) },
		{ "Outbox:PollingInterval", options => options.Outbox.PollingInterval = TimeSpan.FromSeconds(61) },
		{ "Outbox:BatchSize", options => options.Outbox.BatchSize = 0 },
		{ "Outbox:BatchSize", options => options.Outbox.BatchSize = 101 },
	};

	/// <summary>
	/// Gets the values on their limits.
	/// </summary>
	public static TheoryData<Action<RefreshJobsOptions>> AcceptedValues => new()
	{
		options => options.ServerName = "jobs-sha-0123456789ab",
		options => options.WorkerCount = 1,
		options => options.WorkerCount = 4,
		options => options.CleanupCron = "0 3 * * 0",
		options => options.AvailabilitySegmentsCron = "0 6 * * *",
		options => options.AvailabilityCleanupCron = "5 * * * *",
		options => options.StuckRunAfter = TimeSpan.FromMinutes(10),
		options => options.StuckRunAfter = TimeSpan.FromHours(24),
		options => options.Upstream.PageSize = 1,
		options => options.Upstream.PageSize = 5000,
		options => options.Upstream.MaxPages = 1,
		options => options.Upstream.MaxPages = 200,
		options => options.Upstream.MaxResponseBytes = 1_048_576,
		options => options.Upstream.MaxResponseBytes = 67_108_864,
		options => options.Upstream.MaxConcurrentRequestsPerHost = 1,
		options => options.Upstream.MaxConcurrentRequestsPerHost = 4,
		options => options.Upstream.TileSpanDegrees = 0.26,
		options => options.HangfirePoolSize = 2,
		options => options.HangfirePoolSize = 10,
		options => options.Outbox.PollingInterval = TimeSpan.FromSeconds(1),
		options => options.Outbox.PollingInterval = TimeSpan.FromSeconds(60),
		options => options.Outbox.BatchSize = 1,
		options => options.Outbox.BatchSize = 100,
	};
	#endregion
}
