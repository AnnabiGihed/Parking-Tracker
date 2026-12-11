using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.Shared.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The permission row under the verdict banner (ui-design.md section 5.2) that asks the user to turn location on, or to allow
///              it all the time, driven by the <see cref="LocationPermissionViewModel"/>. It has one primary button; "Later" is a text button.
/// </summary>
public sealed partial class PermissionBanner : ViewModelComponent<LocationPermissionViewModel>
{
	#region Properties
	/// <summary>
	/// Gets the CSS classes of the row, which is hidden when there is nothing to ask.
	/// </summary>
	private string BannerClass => ViewModel.Banner == PermissionBannerKind.None ? "perm-row hidden" : "perm-row"; // not-user-text: CSS classes
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "Turn on".
	/// </summary>
	/// <returns>A task that completes when the request was handled.</returns>
	private Task OnTurnOnAsync() => ViewModel.TurnOnAsync();

	/// <summary>
	/// Handles "Allow".
	/// </summary>
	/// <returns>A task that completes when the request was handled.</returns>
	private Task OnAllowAsync() => ViewModel.AllowAlwaysAsync();

	/// <summary>
	/// Handles "Later".
	/// </summary>
	/// <returns>A task that completes when the banner was hidden.</returns>
	private Task OnLaterAsync() => ViewModel.PostponeAsync();
	#endregion
}
