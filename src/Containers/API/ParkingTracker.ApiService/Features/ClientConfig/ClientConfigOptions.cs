namespace ParkingTracker.ApiService.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings behind <c>GET /api/v1/client-config</c> (ADR-0039): the oldest app version that may run and the newest one
///              that is published. The latest version only exists so that start-up refuses a minimum above any release: raise the minimum
///              after the release is published. The data source is always <see cref="Api"/> (ADR-0043); the two old mode settings are still
///              read so that a deployment that holds one of the removed modes starts, and are ignored with a warning.
///              A minimum can be dated (ADR-0043 section 7): <see cref="MinimumAppVersion"/> takes effect on
///              <see cref="MinimumAppVersionEffectiveOn"/>, and until that day the server answers <see cref="PreviousMinimumAppVersion"/>, so
///              a phone gets a week to update before it is locked out.
/// </summary>
public sealed class ClientConfigOptions
{
	#region Constants
	/// <summary>
	/// The configuration section of the settings.
	/// </summary>
	public const string SectionName = "ClientConfig";

	/// <summary>
	/// The one data source mode: the phone reads the API only, and a source that is out of date or unavailable gives "can't verify".
	/// </summary>
	public const string Api = "Api";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the data source mode that older deployments set for every account. It is read only to warn: the server always
	/// answers <see cref="Api"/>, so any other value (the removed <c>Upstream</c> and <c>ApiWithUpstreamFallback</c>) has no effect.
	/// </summary>
	public string? DataSourceMode { get; set; }

	/// <summary>
	/// Gets or sets the data source mode that older deployments set for the accounts on the admin allow-list. It is read only to warn,
	/// like <see cref="DataSourceMode"/>.
	/// </summary>
	public string? OwnerDataSourceMode { get; set; }

	/// <summary>
	/// Gets or sets the oldest app version that may run, as <c>major.minor.build</c>.
	/// </summary>
	public string MinimumAppVersion { get; set; } = "0.0.0";

	/// <summary>
	/// Gets or sets the minimum that is answered until <see cref="MinimumAppVersionEffectiveOn"/>, as <c>major.minor.build</c>. It
	/// is not read when no date is set.
	/// </summary>
	public string PreviousMinimumAppVersion { get; set; } = "0.0.0";

	/// <summary>
	/// Gets or sets the first day (UTC) on which <see cref="MinimumAppVersion"/> applies, or <see langword="null"/> when it applies at once.
	/// </summary>
	public DateOnly? MinimumAppVersionEffectiveOn { get; set; }

	/// <summary>
	/// Gets or sets the newest app version that is published, as <c>major.minor.build</c>.
	/// </summary>
	public string LatestAppVersion { get; set; } = "0.0.0";
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets the minimum app version the server answers at a moment.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns><see cref="MinimumAppVersion"/> when it applies at once or its day has come, <see cref="PreviousMinimumAppVersion"/> before.</returns>
	public string MinimumAppVersionAt(DateTimeOffset now)
	{
		return MinimumAppVersionEffectiveOn is { } effectiveOn && DateOnly.FromDateTime(now.UtcDateTime) < effectiveOn
			? PreviousMinimumAppVersion
			: MinimumAppVersion;
	}
	#endregion
}
