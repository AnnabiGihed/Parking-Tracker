using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Features.Shell.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The opaque layer that covers the map while a tab other than Here is shown (ui-design.md section 2): it draws the view of
///              the Car, Places or Account tab between the top of the screen and the tab bar. It draws nothing under the Here tab.
///              The map is not part of it and is never unmounted, so it keeps its position and layers.
/// </summary>
public sealed partial class TabViews : ViewModelComponent<ShellViewModel>
{
	#region Private Helpers
	/// <summary>
	/// Gets the id of the tab that labels the layer.
	/// </summary>
	private string LabelledBy => ViewModel.Current switch
	{
		AppTab.Car => "tabCar",
		AppTab.Places => "tabPlaces",
		_ => "tabAccount",
	};
	#endregion
}
