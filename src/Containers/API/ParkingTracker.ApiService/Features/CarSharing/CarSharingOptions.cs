namespace ParkingTracker.ApiService.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the shared car (ADR-0058).
/// </summary>
public sealed class CarSharingOptions
{
	#region Constants
	/// <summary>
	/// The name of the configuration section.
	/// </summary>
	public const string SectionName = "CarSharing";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets a value indicating whether a car can be shared; off by default.
	/// </summary>
	public bool Enabled { get; set; }
	#endregion
}
