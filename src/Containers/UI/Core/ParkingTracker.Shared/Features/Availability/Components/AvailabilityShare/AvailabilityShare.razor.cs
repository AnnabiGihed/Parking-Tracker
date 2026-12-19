using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Availability;

namespace ParkingTracker.Shared.Features.Availability.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The switch "Share when I park and leave, anonymously" of the Account tab and the sheet that explains what is sent the first
///              time it is turned on (ADR-0045 section 4). The <see cref="AvailabilitySharingViewModel"/> decides what the switch shows; only the
///              confirmation in the sheet turns sharing on, and closing the sheet leaves it off.
/// </summary>
public sealed partial class AvailabilityShare : ViewModelComponent<AvailabilitySharingViewModel>
{
	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ViewModel.LoadAsync();
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles the switch being turned.
	/// </summary>
	/// <param name="isOn">Whether the switch was turned on.</param>
	/// <returns>A task that completes when the switch shows the saved value or the sheet is open.</returns>
	private Task OnChangedAsync(bool isOn) => ViewModel.SwitchAsync(isOn);

	/// <summary>
	/// Handles the confirmation in the sheet.
	/// </summary>
	/// <returns>A task that completes when sharing was saved as on, or the failure was shown.</returns>
	private Task OnConfirmAsync() => ViewModel.ConfirmAsync();

	/// <summary>
	/// Handles "Not now" in the sheet, which leaves sharing off.
	/// </summary>
	private void OnCancel() => ViewModel.Close();
	#endregion
}
