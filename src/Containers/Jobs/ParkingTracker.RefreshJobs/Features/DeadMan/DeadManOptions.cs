namespace ParkingTracker.RefreshJobs.Features.DeadMan;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The dead-man check URLs of the refresh jobs, bound from the section <see cref="SectionName"/>. The server mounts one
///              secret file per check, <c>deadman_refresh_region_url</c>, <c>deadman_refresh_roadworks_url</c>, <c>deadman_refresh_bruxelles_url</c>
///              and <c>deadman_refresh_municipalities_url</c> (one check shared by every municipality) in the secrets folder, plus <c>deadman_check_city_documents_url</c>
///              (the City documents check) and <c>deadman_shadow_url</c> (read by the shadow host only); the host reads them by those names when the section holds no value. A missing or empty file, or an empty value, means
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

	/// <summary>
	/// The name of the secret file that holds the URL of the check of the City documents.
	/// </summary>
	public const string CityDocumentsFile = "deadman_check_city_documents_url";

	/// <summary>
	/// The name of the secret file that holds the URL of the shared check of the other municipalities.
	/// </summary>
	public const string MunicipalitiesFile = "deadman_refresh_municipalities_url";

	/// <summary>
	/// The name of the secret file that holds the URL of the check of the shadow comparison, which only the shadow host reads.
	/// </summary>
	public const string ShadowFile = "deadman_shadow_url";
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
	/// Gets or sets the URL pinged after a check of the City documents that succeeded.
	/// </summary>
	public string? CityDocuments { get; set; }

	/// <summary>
	/// Gets or sets the URL pinged after a monthly run of the car models that succeeded. It is read from the configuration only
	/// (<c>DeadMan__VehicleModels</c>): the server mounts no secret file for it, because the job runs once a month and a check is
	/// optional (ADR-0048).
	/// </summary>
	public string? VehicleModels { get; set; }

	/// <summary>
	/// Gets or sets the URL the shadow host pings after a comparison run; the jobs host never reads it.
	/// </summary>
	public string? Shadow { get; set; }

	/// <summary>
	/// Gets or sets the URL pinged after a daily run of the City of Brussels that succeeded.
	/// </summary>
	public string? Bruxelles { get; set; }

	/// <summary>
	/// Gets or sets the URL pinged once every municipality has a daily run that succeeded for the day.
	/// </summary>
	public string? Municipalities { get; set; }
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
		Municipalities = string.IsNullOrWhiteSpace(Municipalities) ? ReadFile(Path.Combine(secretsDirectory, MunicipalitiesFile)) : Municipalities;
		CityDocuments = string.IsNullOrWhiteSpace(CityDocuments) ? ReadFile(Path.Combine(secretsDirectory, CityDocumentsFile)) : CityDocuments;
		Shadow = string.IsNullOrWhiteSpace(Shadow) ? ReadFile(Path.Combine(secretsDirectory, ShadowFile)) : Shadow;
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
