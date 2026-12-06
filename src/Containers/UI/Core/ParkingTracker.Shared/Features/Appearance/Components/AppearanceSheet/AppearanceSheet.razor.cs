using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Appearance;

namespace ParkingTracker.Shared.Features.Appearance.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The small bottom sheet where the user chooses the colour scheme: follow the phone, light or dark (ui-design.md section 5.5).
///              A choice is saved and applied at once and the sheet closes. It is shown through the <c>DialogBridge</c>, which also
///              closes it with the back button of the phone.
/// </summary>
public sealed partial class AppearanceSheet : ViewModelComponent<AppearanceViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles a tap on a choice: saves it and closes the sheet.
	/// </summary>
	/// <param name="mode">The choice that was tapped.</param>
	/// <returns>A task that completes when the choice was saved.</returns>
	private async Task OnChooseAsync(AppearanceMode mode)
	{
		await ViewModel.SetModeAsync(mode);
		ViewModel.Close();
	}
	#endregion
}
