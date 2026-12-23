using Microsoft.AspNetCore.Components;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.SpotCheck;

namespace ParkingTracker.Shared.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The spot details sheet (ui-design.md screen 9), opened from the verdict banner through a <c>DialogBridge</c>: Why (the rule
///              in a sentence, the tariff for others and the payment applications), Watch out (the notes as check chips), how the answer
///              was checked (the chips of the check) and "I parked here". The texts are plain and escaped by Razor.
/// </summary>
public sealed partial class SpotDetailsSheet : ViewModelComponent<SpotDetailsViewModel>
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

	/// <summary>
	/// Gets or sets the choice of the exact parking space, offered once the car is saved.
	/// </summary>
	[Inject]
	public SpaceChoiceViewModel SpaceChoice { get; set; } = null!;

	/// <summary>
	/// Gets or sets the launcher that opens a payment application.
	/// </summary>
	[Inject]
	public ILinkLauncher Launcher { get; set; } = null!;
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "I parked here": saves the car, closes the sheet and shows the Car tab, then the map when the exact parking space can
	/// be chosen.
	/// </summary>
	/// <returns>A task that completes when the car was saved.</returns>
	private async Task OnParkedHereAsync()
	{
		if (await Car.SaveHereAsync())
		{
			ViewModel.Close();

			// The Car tab comes first, because the spaces may wait for the network.
			Tabs.Select(AppTab.Car);
			if (await SpaceChoice.OfferAsync())
			{
				Tabs.Select(AppTab.Here);
			}
		}
	}

	/// <summary>
	/// Handles a payment application.
	/// </summary>
	/// <param name="app">The application to open.</param>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	private async Task OnPayAppAsync(PayApp app)
	{
		await Launcher.OpenAsync(app.Address);
	}
	#endregion
}
