using Microsoft.AspNetCore.Components;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The Car tab (ui-design.md section 5.3). With a saved car it shows the address, when it was parked, what the app said, the
///              timer as a ring with the time left (warn colour under 15 minutes, pay colour once over), "Walk to my car", "+30 min",
///              "I left" and "Show on map", which returns to Here and shows the car on the map. Without a car it invites the user to
///              save where they park. Both states carry the parking alerts switch. The timer itself is set in a sheet (<see cref="TimerSheet"/>).
/// </summary>
public sealed partial class CarView : ViewModelComponent<CarViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the tab shell, which "Show on map" returns to Here.
	/// </summary>
	[Inject]
	public ShellViewModel Tabs { get; set; } = null!;
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gets the CSS class of the ring for the urgency of the timer.
	/// </summary>
	private string ToneClass => ViewModel.Tone switch
	{
		TimerTone.Over => "over",
		TimerTone.Warn => "warn",
		_ => "calm",
	};
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "My car is here".
	/// </summary>
	/// <returns>A task that completes when the car was saved or the missing position was reported.</returns>
	private async Task OnSaveHereAsync()
	{
		await ViewModel.SaveHereAsync();
	}

	/// <summary>
	/// Handles "Show on map": shows the Here tab and asks the map to show the car.
	/// </summary>
	private void OnShow()
	{
		Tabs.Select(AppTab.Here);
		ViewModel.ShowOnMap();
	}

	/// <summary>
	/// Handles "I left".
	/// </summary>
	/// <returns>A task that completes when the car was forgotten.</returns>
	private Task OnForgetAsync() => ViewModel.ForgetAsync();

	/// <summary>
	/// Handles "+30 min".
	/// </summary>
	/// <returns>A task that completes when the timer was set or refused.</returns>
	private Task<bool> OnAddTimeAsync() => ViewModel.AddTimeAsync();

	/// <summary>
	/// Handles "Walk to my car".
	/// </summary>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	private Task OnWalkAsync() => ViewModel.WalkToCarAsync();

	/// <summary>
	/// Handles the buttons that open the timer sheet.
	/// </summary>
	private void OnOpenTimer() => ViewModel.OpenTimerSheet();

	/// <summary>
	/// Handles the parking alerts switch.
	/// </summary>
	/// <param name="enabled">The new state of the switch.</param>
	/// <returns>A task that completes when the switch is saved and the service follows it.</returns>
	private Task OnAlertsChangedAsync(bool enabled) => ViewModel.SetAlertsAsync(enabled);
	#endregion
}
