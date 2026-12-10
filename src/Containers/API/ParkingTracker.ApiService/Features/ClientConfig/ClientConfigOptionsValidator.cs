using Microsoft.Extensions.Options;

namespace ParkingTracker.ApiService.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Refuses to start with client settings the phone could not use: a data source mode that is not Upstream,
///              ApiWithUpstreamFallback or Api, a version that is not <c>major.minor.build</c> and a minimum version above the latest
///              one, which would lock every phone out of the app.
/// </summary>
public sealed class ClientConfigOptionsValidator : IValidateOptions<ClientConfigOptions>
{
	#region IValidateOptions Implementation
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, ClientConfigOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		var failures = new List<string>();
		CheckMode(options.DataSourceMode, nameof(ClientConfigOptions.DataSourceMode), failures);
		CheckMode(options.OwnerDataSourceMode, nameof(ClientConfigOptions.OwnerDataSourceMode), failures);
		var minimumValid = TryParseVersion(options.MinimumAppVersion, nameof(ClientConfigOptions.MinimumAppVersion), failures, out var minimum);
		var latestValid = TryParseVersion(options.LatestAppVersion, nameof(ClientConfigOptions.LatestAppVersion), failures, out var latest);
		if (minimumValid && latestValid && minimum > latest)
		{
			failures.Add($"{ClientConfigOptions.SectionName}:{nameof(ClientConfigOptions.MinimumAppVersion)} must not be above {ClientConfigOptions.SectionName}:{nameof(ClientConfigOptions.LatestAppVersion)}."); // not-user-text: start-up configuration error for the operator, never shown to a user
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks that a mode is one the server knows.
	/// </summary>
	/// <param name="mode">The configured mode.</param>
	/// <param name="key">The name of the setting.</param>
	/// <param name="failures">Collects the failure messages.</param>
	private static void CheckMode(string? mode, string key, List<string> failures)
	{
		if (!ClientConfigOptions.Modes.Contains(mode, StringComparer.Ordinal))
		{
			failures.Add($"{ClientConfigOptions.SectionName}:{key} must be one of {string.Join(", ", ClientConfigOptions.Modes)}."); // not-user-text: start-up configuration error for the operator, never shown to a user
		}
	}

	/// <summary>
	/// Parses a version setting.
	/// </summary>
	/// <param name="text">The configured version.</param>
	/// <param name="key">The name of the setting.</param>
	/// <param name="failures">Collects the failure messages.</param>
	/// <param name="version">The parsed version when the text is valid.</param>
	/// <returns><see langword="true"/> when the text is a version of three numbers.</returns>
	private static bool TryParseVersion(string? text, string key, List<string> failures, out Version version)
	{
		if (Version.TryParse(text, out var parsed) && parsed.Build >= 0 && parsed.Revision < 0)
		{
			version = parsed;
			return true;
		}

		version = new Version(0, 0, 0);
		failures.Add($"{ClientConfigOptions.SectionName}:{key} must be a version of the form major.minor.build."); // not-user-text: start-up configuration error for the operator, never shown to a user
		return false;
	}
	#endregion
}
