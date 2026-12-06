using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Navigation;

namespace ParkingTracker.Shared.Features.Navigation.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The small bottom sheet where the user chooses the application "Go there" opens: Waze or Google Maps (ui-design.md
///              section 5.5). A choice is saved at once and the sheet closes. It is shown through the <c>DialogBridge</c>, which also
///              closes it with the back button of the phone.
/// </summary>
public sealed partial class NavigationAppSheet : ViewModelComponent<NavigationAppViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles a tap on a choice: saves it and closes the sheet.
	/// </summary>
	/// <param name="app">The choice that was tapped.</param>
	/// <returns>A task that completes when the choice was saved.</returns>
	private async Task OnChooseAsync(NavigationApp app)
	{
		await ViewModel.SetAsync(app);
		ViewModel.Close();
	}
	#endregion
}
