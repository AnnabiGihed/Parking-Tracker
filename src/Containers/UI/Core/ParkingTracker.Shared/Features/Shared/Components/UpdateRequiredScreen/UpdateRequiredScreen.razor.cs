using Microsoft.AspNetCore.Components;
using ParkingTracker.Application.Features.Shared.Abstractions;

namespace ParkingTracker.Shared.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The screen that blocks the app when its version is older than the minimum version the server asks for (architecture 5.9).
///              It says so in plain words and links to the latest release, where the new version is published. The shell of the app shows
///              it also for the minimum version kept from the last answer, so an offline start is blocked as well.
/// </summary>
public sealed partial class UpdateRequiredScreen : ComponentBase
{
	#region Constants
#pragma warning disable S1075 // The release page of the app is a fixed public address, not configuration.
	/// <summary>
	/// The page of the latest release, where the new version of the app is published.
	/// </summary>
	public const string LatestReleaseUrl = "https://github.com/AnnabiGihed/Parking-Tracker/releases/latest";
#pragma warning restore S1075

	/// <summary>
	/// What the screen tells the user.
	/// </summary>
	public const string MessageText = "This version of Parking Tracker is too old to keep working. Install the latest version, then open the app again.";
	#endregion

	#region Injected Services
	/// <summary>
	/// Gets or sets the launcher that opens the release page in the browser.
	/// </summary>
	[Inject]
	public ILinkLauncher Launcher { get; set; } = null!;
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "Get the latest version".
	/// </summary>
	/// <returns>A task that completes when the browser was asked to open the page.</returns>
	private async Task OnUpdateAsync()
	{
		_ = await Launcher.OpenAsync(new Uri(LatestReleaseUrl)).ConfigureAwait(true);
	}
	#endregion
}
