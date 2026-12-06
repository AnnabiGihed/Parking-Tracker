using Microsoft.AspNetCore.Components;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.SpotCheck;

namespace ParkingTracker.Shared.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the bottom sheet shows for the answer: the one primary button
///              "I parked here" (<c>#parkedHere</c>). The tariff, the notes and the payment applications are in the spot details sheet.
/// </summary>
public sealed partial class SpotActions : ViewModelComponent<SpotCheckViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the parked car, which "I parked here" saves.
	/// </summary>
	[Inject]
	public CarViewModel Car { get; set; } = null!;

	/// <summary>
	/// Gets or sets the tab shell, which shows the Car tab once the car is saved.
	/// </summary>
	[Inject]
	public ShellViewModel Tabs { get; set; } = null!;
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "I parked here": saves the car and shows the Car tab.
	/// </summary>
	/// <returns>A task that completes when the car was saved.</returns>
	private async Task OnParkedHereAsync()
	{
		if (await Car.SaveHereAsync())
		{
			Tabs.Select(AppTab.Car);
		}
	}
	#endregion
}
