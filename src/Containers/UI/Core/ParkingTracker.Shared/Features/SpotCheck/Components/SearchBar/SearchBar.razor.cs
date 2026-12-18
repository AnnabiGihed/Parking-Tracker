using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;

namespace ParkingTracker.Shared.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The search bar at the top of the screen: a search icon and a text box that
///              looks an address up through the <see cref="SearchViewModel"/> on submit. When
///              the search finds several places, the list of matches opens under the bar.
/// </summary>
public sealed partial class SearchBar : ViewModelComponent<SearchViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the JavaScript runtime that closes the keyboard.
	/// </summary>
	[Inject]
	public IJSRuntime JS { get; set; } = null!;
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles the submit of the search form: closes the keyboard, so that it does not cover the map and the list of matches, and
	/// then looks the text up.
	/// </summary>
	/// <returns>A task that completes when the result was shown.</returns>
	private async Task OnSubmitAsync()
	{
		await JS.CloseKeyboardAsync();
		await ViewModel.SubmitAsync();
	}

	/// <summary>
	/// Handles the request to close the list of matches, which comes from the back button.
	/// </summary>
	private void OnCloseList() => ViewModel.CloseList();
	#endregion
}
