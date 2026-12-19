namespace ParkingTracker.ApiService.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of spot availability (ADR-0045 section 6): the server kill switch, off by default so a deployment sends and
///              publishes nothing until the owner switches it on after the privacy notice is live. The minimum app version is not set here:
///              it is the one <c>GET /client-config</c> serves, which <see cref="AvailabilitySettings"/> reads.
/// </summary>
public sealed class AvailabilityOptions
{
	#region Constants
	/// <summary>
	/// The configuration section of the settings.
	/// </summary>
	public const string SectionName = "Availability";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets a value indicating whether the server receives and publishes spot availability, and tells the phone to send and show it.
	/// </summary>
	public bool Enabled { get; set; }
	#endregion
}
