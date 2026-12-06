namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The allow-list of admin accounts, read from the same <c>admin_subjects</c> secret the API reads (one raw Google
///              subject per line). The admin app compares the raw subject; it never receives the key the API hashes subjects with.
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
	/// Gets or sets the Google subjects of the admins, separated by line breaks; empty when nobody may sign in.
	/// </summary>
	public string? Subjects { get; set; }
	#endregion
}
