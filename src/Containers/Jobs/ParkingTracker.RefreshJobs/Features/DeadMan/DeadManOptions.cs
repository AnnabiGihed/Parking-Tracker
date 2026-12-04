namespace ParkingTracker.RefreshJobs.Features.DeadMan;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The dead-man check URLs of the refresh jobs, bound from the section <see cref="SectionName"/>. The server mounts one
///              secret file per check, <c>deadman_refresh_region_url</c>, <c>deadman_refresh_roadworks_url</c> and <c>deadman_refresh_bruxelles_url</c> in the secrets folder;
///              the host reads them by those names when the section holds no value. A missing or empty file, or an empty value, means
///              no ping. A URL is a secret and is never logged.
/// </summary>
public sealed class DeadManOptions
{
	#region Constants
	/// <summary>
	/// The name of the configuration section.
	/// </summary>
	public const string SectionName = "DeadMan";

	/// <summary>
	/// The name of the secret file that holds the URL of the daily region check.
	/// </summary>
	public const string RegionFile = "deadman_refresh_region_url";

	/// <summary>
	/// The name of the secret file that holds the URL of the roadworks check.
	/// </summary>
	public const string RoadworksFile = "deadman_refresh_roadworks_url";

	/// <summary>
	/// The name of the secret file that holds the URL of the daily check of the City of Brussels.
	/// </summary>
	public const string BruxellesFile = "deadman_refresh_bruxelles_url";

	/// <summary>
	/// The key of the dead-man check of the City of Brussels, the area code of its refresh job.
	/// </summary>
	public const string BruxellesKey = "bruxelles";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the URL pinged after a daily region run that succeeded.
	/// </summary>
	public string? Region { get; set; }

	/// <summary>
	/// Gets or sets the URL pinged after a roadworks run that succeeded.
	/// </summary>
	public string? Roadworks { get; set; }

	/// <summary>
	/// Gets or sets the URL pinged after a daily run of the City of Brussels that succeeded.
	/// </summary>
	public string? Bruxelles { get; set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Fills the URLs that the configuration left empty from the secret files of a folder; a missing file leaves the URL empty.
	/// </summary>
	/// <param name="secretsDirectory">The folder of the secret files.</param>
	public void ReadMissingFrom(string secretsDirectory)
	{
		Region = string.IsNullOrWhiteSpace(Region) ? ReadFile(Path.Combine(secretsDirectory, RegionFile)) : Region;
		Roadworks = string.IsNullOrWhiteSpace(Roadworks) ? ReadFile(Path.Combine(secretsDirectory, RoadworksFile)) : Roadworks;
		Bruxelles = string.IsNullOrWhiteSpace(Bruxelles) ? ReadFile(Path.Combine(secretsDirectory, BruxellesFile)) : Bruxelles;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads a secret file.
	/// </summary>
	/// <param name="path">The path of the file.</param>
	/// <returns>The trimmed text, or <see langword="null"/> when the file is missing or unreadable.</returns>
	private static string? ReadFile(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}
	#endregion
}
