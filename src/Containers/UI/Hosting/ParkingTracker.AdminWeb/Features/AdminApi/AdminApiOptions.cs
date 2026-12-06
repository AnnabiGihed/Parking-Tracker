namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Where the admin app finds the API. On the server it is the internal address <c>http://parking-api:8080/</c>, because the
///              proxy blocks the admin routes from the internet; locally it is the service name of the API in the Aspire host.
/// </summary>
public sealed class AdminApiOptions
{
	#region Constants
	/// <summary>
	/// The configuration section of the settings.
	/// </summary>
	public const string SectionName = "AdminApi";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the base address of the API, for example <c>http://parking-api:8080/</c>.
	/// </summary>
	public string? BaseAddress { get; set; }
	#endregion
}
