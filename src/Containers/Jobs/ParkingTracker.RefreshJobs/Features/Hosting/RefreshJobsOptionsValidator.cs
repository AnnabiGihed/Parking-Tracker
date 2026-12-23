using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.RefreshJobs.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Refuses to start with settings the jobs host cannot run on: a server name the deploy gate cannot match, a worker
///              count or pool size outside what the shared server connection budget allows, a heartbeat schedule that is not a
///              cron shape, or an outbox drain outside its limits. Messages name the key and never carry a secret.
/// </summary>
public sealed partial class RefreshJobsOptionsValidator : IValidateOptions<RefreshJobsOptions>
{
	#region Constants
	/// <summary>
	/// The longest application token accepted; the tokens of the service are about 25 characters.
	/// </summary>
	private const int MaximumAppTokenLength = 200;
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, RefreshJobsOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		var failures = new List<string>();
		if (!ServerNamePattern().IsMatch(options.ServerName ?? string.Empty))
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:ServerName must be 1 to 63 lower-case letters, digits or hyphens, starting with a letter or digit."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (options.WorkerCount is < 1 or > 4)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:WorkerCount must be between 1 and 4."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		ValidateSchedules(options, failures);

		if (options.StuckRunAfter < TimeSpan.FromMinutes(10) || options.StuckRunAfter > TimeSpan.FromHours(24))
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:StuckRunAfter must be between 10 minutes and 24 hours."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (options.HangfirePoolSize is < 2 or > 10)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:HangfirePoolSize must be between 2 and 10."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (options.Outbox is null)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:Outbox is not configured."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}
		else
		{
			ValidateOutbox(options.Outbox, failures);
		}

		if (options.Upstream is null)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:Upstream is not configured."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}
		else
		{
			ValidateUpstream(options.Upstream, failures);
		}

		ValidateRdw(options.Rdw, failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks that each recurring schedule of the host is a cron expression.
	/// </summary>
	/// <param name="options">The settings.</param>
	/// <param name="failures">Collects the messages of the values that are refused.</param>
	private static void ValidateSchedules(RefreshJobsOptions options, List<string> failures)
	{
		var schedules = new (string Key, string Cron)[]
		{
			(nameof(RefreshJobsOptions.HeartbeatCron), options.HeartbeatCron),
			(nameof(RefreshJobsOptions.CleanupCron), options.CleanupCron),
			(nameof(RefreshJobsOptions.AvailabilitySegmentsCron), options.AvailabilitySegmentsCron),
			(nameof(RefreshJobsOptions.AvailabilityCleanupCron), options.AvailabilityCleanupCron),
			(nameof(RefreshJobsOptions.OccupiedSpacesCleanupCron), options.OccupiedSpacesCleanupCron),
		};
		failures.AddRange(schedules
			.Where(schedule => RefreshSchedule.Create(schedule.Cron, enabled: true).IsFailure)
			.Select(schedule => $"{RefreshJobsOptions.SectionName}:{schedule.Key} must be a cron expression of five or six fields.")); // not-user-text: diagnostic of the jobs host, logged and never shown
	}

	/// <summary>
	/// Checks the outbox drain settings.
	/// </summary>
	/// <param name="outbox">The settings.</param>
	/// <param name="failures">Collects the messages of the values that are refused.</param>
	private static void ValidateOutbox(RefreshJobsOptions.OutboxDrainSettings outbox, List<string> failures)
	{
		if (outbox.PollingInterval < TimeSpan.FromSeconds(1) || outbox.PollingInterval > TimeSpan.FromSeconds(60))
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:Outbox:PollingInterval must be between 1 and 60 seconds."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (outbox.BatchSize is < 1 or > 100)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:Outbox:BatchSize must be between 1 and 100."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}
	}

	/// <summary>
	/// Checks the upstream settings. A span of at least 0.26 degrees keeps the region in one tile, so no feature can come twice; the
	/// municipality tiles of a later pull request bring their own de-duplication.
	/// </summary>
	/// <param name="upstream">The settings.</param>
	/// <param name="failures">Collects the messages of the values that are refused.</param>
	private static void ValidateUpstream(RefreshJobsOptions.UpstreamSettings upstream, List<string> failures)
	{
		var prefix = $"{RefreshJobsOptions.SectionName}:Upstream";
		if (upstream.PageSize is < 1 or > 5000)
		{
			failures.Add($"{prefix}:PageSize must be between 1 and 5000."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (upstream.MaxPages is < 1 or > 200)
		{
			failures.Add($"{prefix}:MaxPages must be between 1 and 200."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (upstream.MaxResponseBytes is < 1_048_576 or > 67_108_864)
		{
			failures.Add($"{prefix}:MaxResponseBytes must be between 1 MiB and 64 MiB."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (upstream.MaxConcurrentRequestsPerHost is < 1 or > 4)
		{
			failures.Add($"{prefix}:MaxConcurrentRequestsPerHost must be between 1 and 4."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (double.IsNaN(upstream.TileSpanDegrees) || upstream.TileSpanDegrees < 0.26)
		{
			failures.Add($"{prefix}:TileSpanDegrees must be at least 0.26."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}
	}

	/// <summary>
	/// Checks the settings of the RDW read. The token is never put in a message.
	/// </summary>
	/// <param name="rdw">The settings, or <see langword="null"/> when the section was cleared.</param>
	/// <param name="failures">Collects the messages of the values that are refused.</param>
	private static void ValidateRdw(RefreshJobsOptions.RdwSettings? rdw, List<string> failures)
	{
		var prefix = $"{RefreshJobsOptions.SectionName}:Rdw";
		if (rdw is null)
		{
			failures.Add($"{prefix} is not configured."); // not-user-text: diagnostic of the jobs host, logged and never shown
			return;
		}

		if (rdw.Timeout < TimeSpan.FromSeconds(10) || rdw.Timeout > TimeSpan.FromMinutes(10))
		{
			failures.Add($"{prefix}:Timeout must be between 10 seconds and 10 minutes."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}

		if (rdw.AppToken is null || rdw.AppToken.Length > MaximumAppTokenLength || rdw.AppToken.Any(char.IsControl))
		{
			failures.Add($"{prefix}:AppToken must be empty or at most {MaximumAppTokenLength} characters without control characters."); // not-user-text: diagnostic of the jobs host, logged and never shown
		}
	}

	/// <summary>
	/// The shape of a server name.
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex("^[a-z0-9][a-z0-9-]{0,62}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ServerNamePattern();
	#endregion
}
