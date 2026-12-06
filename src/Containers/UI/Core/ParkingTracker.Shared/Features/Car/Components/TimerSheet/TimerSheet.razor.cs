using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Car;

namespace ParkingTracker.Shared.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The sheet that sets the parking timer: the presets, the minutes field, "Start" and, while a timer runs, "Stop the
///              timer". It is shown as a bottom sheet through the <c>DialogBridge</c>, which also closes it with the back button of the
///              phone, and it closes itself once the timer started or stopped.
/// </summary>
public sealed partial class TimerSheet : ViewModelComponent<CarViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles a preset button of the timer.
	/// </summary>
	/// <param name="minutes">The length of the preset.</param>
	private void OnPreset(int minutes) => ViewModel.SetMinutes(minutes);

	/// <summary>
	/// Handles an edit of the minutes field; an empty field counts as zero, which the timer raises to its minimum.
	/// </summary>
	/// <param name="minutes">The new value of the field, or <see langword="null"/> when it was emptied.</param>
	private void OnMinutesChanged(int? minutes) => ViewModel.SetMinutes(minutes ?? 0);

	/// <summary>
	/// Handles "Start": the sheet closes when the timer started, and stays open when it was refused so that the reason can be read.
	/// </summary>
	/// <returns>A task that completes when the timer started or was refused.</returns>
	private async Task OnStartAsync()
	{
		if (await ViewModel.StartTimerAsync())
		{
			ViewModel.Close();
		}
	}

	/// <summary>
	/// Handles "Stop the timer": the timer is stopped and the sheet closes.
	/// </summary>
	/// <returns>A task that completes when the timer is stopped.</returns>
	private async Task OnStopAsync()
	{
		await ViewModel.StopTimerAsync();
		ViewModel.Close();
	}
	#endregion
}
