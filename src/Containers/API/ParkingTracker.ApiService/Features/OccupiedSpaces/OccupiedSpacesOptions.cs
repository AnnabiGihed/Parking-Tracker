namespace ParkingTracker.ApiService.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the occupied parking spaces (ADR-0054): one switch, off by default, so a deployment shows nothing until the owner
///              switches it on after the privacy notice is live.
/// </summary>
public sealed class OccupiedSpacesOptions
{
	#region Constants
	/// <summary>
	/// The configuration section of the settings.
	/// </summary>
	public const string SectionName = "OccupiedSpaces";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets a value indicating whether the server takes and shows occupied spaces, and tells the phone to offer them.
	/// </summary>
	public bool Enabled { get; set; }
	#endregion
}
