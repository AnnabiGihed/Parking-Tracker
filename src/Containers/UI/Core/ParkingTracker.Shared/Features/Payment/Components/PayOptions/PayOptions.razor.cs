using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Payment;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.Shared.Features.Payment.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : The payment buttons of the spot details sheet, with the button that copies the saved number plate. The plate is read each
///              time the buttons appear, and its button is left out when none is saved.
/// </summary>
public sealed partial class PayOptions : ViewModelComponent<PayAppsViewModel>
{
	#region Lifecycle Methods
	/// <inheritdoc />
	protected override async Task OnInitializedAsync()
	{
		await ViewModel.LoadPlateAsync();
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles a payment application.
	/// </summary>
	/// <param name="app">The application to open.</param>
	/// <returns>A task that completes when it opened or the user was told that it could not.</returns>
	private async Task OnPayAppAsync(PayApp app)
	{
		await ViewModel.OpenAsync(app);
	}

	/// <summary>
	/// Handles the button that copies the plate.
	/// </summary>
	/// <returns>A task that completes when the plate is on the clipboard.</returns>
	private async Task OnCopyPlateAsync()
	{
		await ViewModel.CopyPlateAsync();
	}
	#endregion
}
