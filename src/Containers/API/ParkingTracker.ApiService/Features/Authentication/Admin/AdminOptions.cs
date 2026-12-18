namespace ParkingTracker.ApiService.Features.Authentication.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the admin access: the Google subject IDs of the accounts that may use the admin endpoints, one per line.
///              The server mounts them as the secret file <c>admin_subjects</c>, which the configuration reads as one text. A missing
///              or empty value makes nobody an admin.
/// </summary>
public sealed class AdminOptions
{
	#region Constants
	/// <summary>
	/// The configuration section of the settings.
	/// </summary>
	public const string SectionName = "Admin";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the allow-list: the Google <c>sub</c> of each admin, one per line; blank lines are ignored.
	/// </summary>
	public string? Subjects { get; set; }
	#endregion
}
