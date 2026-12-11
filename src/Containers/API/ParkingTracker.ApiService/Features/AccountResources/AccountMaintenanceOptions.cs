namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the daily account maintenance (ADR-0043), bound from the <c>AccountMaintenance</c> section: the wait after
///              the start before the first pass (so the host serves requests first) and the wait between two passes. The defaults suit a
///              server that runs all day; a test shortens them.
/// </summary>
public sealed class AccountMaintenanceOptions
{
	#region Constants
	/// <summary>
	/// The name of the configuration section.
	/// </summary>
	public const string SectionName = "AccountMaintenance";

	/// <summary>
	/// The most profiles one pass splits, so a first pass over a large base ends in bounded time and the next pass continues.
	/// </summary>
	public const int MaximumProfilesPerPass = 500;
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the wait between the start of the host and the first pass.
	/// </summary>
	public TimeSpan InitialDelay { get; set; } = TimeSpan.FromHours(1);

	/// <summary>
	/// Gets or sets the wait between two passes.
	/// </summary>
	public TimeSpan Interval { get; set; } = TimeSpan.FromDays(1);
	#endregion
}
