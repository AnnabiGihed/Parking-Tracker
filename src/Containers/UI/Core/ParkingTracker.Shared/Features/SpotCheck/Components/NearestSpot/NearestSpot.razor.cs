using Microsoft.AspNetCore.Components;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Navigation;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;

namespace ParkingTracker.Shared.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The nearest-spot block of the bottom sheet: the search state, the best spot with the walk, one primary "Go there" button
///              that opens the spot in the navigation application chosen in Account, the other application as a text button, both
///              through the link launcher, and the other spots nearby.
/// </summary>
public sealed partial class NearestSpot : ViewModelComponent<NearestSpotViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the navigation application choice, which decides what "Go there" opens.
	/// </summary>
	[Inject]
	public NavigationAppViewModel Navigation { get; set; } = null!;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the CSS classes of the block, which is hidden until a search runs.
	/// </summary>
	private string BlockClass => ViewModel.State == NearestSpotState.Hidden ? "spot hidden" : "spot"; // not-user-text: CSS classes

	/// <summary>
	/// Gets the label of the best spot; the block shows it only while a spot is found.
	/// </summary>
	private string BestLabel => ViewModel.Best?.Label ?? string.Empty;

	/// <summary>
	/// Gets the text of the button of the application that was not chosen.
	/// </summary>
	private string OtherText => NavigationAppViewModel.TextOf(Navigation.Other);
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnInitialized()
	{
		base.OnInitialized();
		Navigation.Changed += OnNavigationChanged;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Navigation.Changed -= OnNavigationChanged;
		}

		base.Dispose(disposing);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "Go there": opens the spot in the application the user chose.
	/// </summary>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	private Task OnGoThereAsync() => ViewModel.OpenAsync(Navigation.Choice);

	/// <summary>
	/// Handles the text button of the other application.
	/// </summary>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	private Task OnGoThereOtherAsync() => ViewModel.OpenAsync(Navigation.Other);

	/// <summary>
	/// Renders the block again when the choice changed. The event can come from any thread.
	/// </summary>
	/// <param name="sender">The navigation application view model.</param>
	/// <param name="e">Not used.</param>
	private void OnNavigationChanged(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);
	#endregion
}
