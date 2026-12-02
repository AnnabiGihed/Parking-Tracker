using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;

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
	#region Public Methods
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, RefreshJobsOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		var failures = new List<string>();
		if (!ServerNamePattern().IsMatch(options.ServerName ?? string.Empty))
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:ServerName must be 1 to 63 lower-case letters, digits or hyphens, starting with a letter or digit.");
		}

		if (options.WorkerCount is < 1 or > 4)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:WorkerCount must be between 1 and 4.");
		}

		if (RefreshSchedule.Create(options.HeartbeatCron, enabled: true).IsFailure)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:HeartbeatCron must be a cron expression of five or six fields.");
		}

		if (options.HangfirePoolSize is < 2 or > 10)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:HangfirePoolSize must be between 2 and 10.");
		}

		if (options.Outbox is null)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:Outbox is not configured.");
		}
		else
		{
			ValidateOutbox(options.Outbox, failures);
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks the outbox drain settings.
	/// </summary>
	/// <param name="outbox">The settings.</param>
	/// <param name="failures">Collects the messages of the values that are refused.</param>
	private static void ValidateOutbox(RefreshJobsOptions.OutboxDrainSettings outbox, List<string> failures)
	{
		if (outbox.PollingInterval < TimeSpan.FromSeconds(1) || outbox.PollingInterval > TimeSpan.FromSeconds(60))
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:Outbox:PollingInterval must be between 1 and 60 seconds.");
		}

		if (outbox.BatchSize is < 1 or > 100)
		{
			failures.Add($"{RefreshJobsOptions.SectionName}:Outbox:BatchSize must be between 1 and 100.");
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
