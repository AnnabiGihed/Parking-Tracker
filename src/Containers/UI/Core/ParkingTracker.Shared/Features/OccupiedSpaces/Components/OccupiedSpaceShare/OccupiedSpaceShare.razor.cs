using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;

namespace ParkingTracker.Shared.Features.OccupiedSpaces.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The switch of the Account tab that shows the exact space of the parked car to other users (ADR-0054), with the sheet that says
///              what they can see. All decisions are in <see cref="OccupiedSpaceSharingViewModel"/>.
/// </summary>
public sealed partial class OccupiedSpaceShare : ViewModelComponent<OccupiedSpaceSharingViewModel>
{
	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ViewModel.LoadAsync();
	#endregion

	#region Event Handlers
	/// <summary>
	/// Passes the position of the switch on.
	/// </summary>
	/// <param name="isOn">The position the driver gave the switch.</param>
	/// <returns>A task that completes when the choice was handled.</returns>
	private Task OnChangedAsync(bool isOn) => ViewModel.SwitchAsync(isOn);

	/// <summary>
	/// Reads the consent again.
	/// </summary>
	/// <returns>A task that completes when the read ended.</returns>
	private Task OnCheckAgainAsync() => ViewModel.LoadAsync();

	/// <summary>
	/// Gives the consent.
	/// </summary>
	/// <returns>A task that completes when the consent was saved or refused.</returns>
	private Task OnConfirmAsync() => ViewModel.ConfirmAsync();

	/// <summary>
	/// Closes the sheet without consent.
	/// </summary>
	private void OnCancel() => ViewModel.Close();
	#endregion
}
