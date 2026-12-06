using Microsoft.AspNetCore.Components;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Features.Shell.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The tab bar at the bottom of the page (ui-design.md section 4.2): four tabs of equal width, an icon over a caption, as a
///              <c>tablist</c> whose tabs carry <c>aria-selected</c>. The Car tab carries the badge <c>#carChip</c>: hidden while no
///              car is saved, the time left (with a hidden "left" or "over") while a timer runs, a dot (with a hidden "car saved")
///              otherwise. The accessible name of the Car tab says the time left in words. The bar is hidden while the map picker
///              is open, so that a tab is not chosen halfway through setting a place.
/// </summary>
public sealed partial class TabBar : ViewModelComponent<ShellViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the parked car, whose timer the badge of the Car tab shows.
	/// </summary>
	[Inject]
	public CarViewModel Car { get; set; } = null!;
	#endregion

	#region Parameters
	/// <summary>
	/// Gets or sets a value indicating whether the bar is hidden.
	/// </summary>
	[Parameter]
	public bool Hidden { get; set; }
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnInitialized()
	{
		base.OnInitialized();
		Car.Changed += OnCarChanged;
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Car.Changed -= OnCarChanged;
		}

		base.Dispose(disposing);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles a tap on a tab.
	/// </summary>
	/// <param name="tab">The tab that was tapped.</param>
	private void OnSelect(AppTab tab) => ViewModel.Select(tab);

	/// <summary>
	/// Renders the bar again when the car or its timer changed, which the badge shows. The event can come from a timer thread.
	/// </summary>
	/// <param name="sender">The car view model.</param>
	/// <param name="e">Not used.</param>
	private void OnCarChanged(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the value of <c>aria-selected</c> of a tab.
	/// </summary>
	/// <param name="tab">The tab.</param>
	/// <returns><c>true</c> for the tab that is shown, <c>false</c> for the others.</returns>
	private string Selected(AppTab tab) => ViewModel.Current == tab ? "true" : "false";

	/// <summary>
	/// Gives the CSS classes of the badge of the Car tab: hidden, the tone of the timer, and the dot while no timer runs.
	/// </summary>
	/// <returns>The classes.</returns>
	private string BadgeClass()
	{
		if (!Car.ChipVisible)
		{
			return "hidden";
		}

		if (string.IsNullOrEmpty(Car.BadgeText))
		{
			return "dot";
		}

		return Car.Tone switch
		{
			TimerTone.Over => "over",
			TimerTone.Warn => "warn",
			_ => string.Empty,
		};
	}
	#endregion
}
