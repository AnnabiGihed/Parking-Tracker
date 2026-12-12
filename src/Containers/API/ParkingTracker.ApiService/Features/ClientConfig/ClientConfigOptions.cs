namespace ParkingTracker.ApiService.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings behind <c>GET /api/v1/client-config</c> (ADR-0039): the data source mode every account gets, the mode of
///              the accounts on the admin allow-list, the oldest app version that may run and the newest one that is published. The
///              latest version only exists so that start-up refuses a minimum above any release: raise the minimum after the release is published.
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
	/// The mode in which the phone reads upstream only.
	/// </summary>
	public const string Upstream = "Upstream";

	/// <summary>
	/// The mode in which the phone reads the API first and upstream when the API fails.
	/// </summary>
	public const string ApiWithUpstreamFallback = "ApiWithUpstreamFallback";

	/// <summary>
	/// The mode in which the phone reads the API only.
	/// </summary>
	public const string Api = "Api";
	#endregion

	#region Static Instances
	/// <summary>
	/// The data source modes the server accepts.
	/// </summary>
	public static readonly IReadOnlyList<string> Modes = [Upstream, ApiWithUpstreamFallback, Api];
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the data source mode of every account that is not on the admin allow-list.
	/// </summary>
	public string DataSourceMode { get; set; } = Upstream;

	/// <summary>
	/// Gets or sets the data source mode of the accounts on the admin allow-list.
	/// </summary>
	public string OwnerDataSourceMode { get; set; } = Upstream;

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
