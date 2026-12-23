using Microsoft.AspNetCore.Components;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shared.Navigation;

namespace ParkingTracker.Shared.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The bar at the bottom of the map while the driver chooses the parking space of the car: the question, the hint to tap a
///              point, "Not in a marked space" and "Confirm". It exists only while the choice is open, and the back button of the
///              phone closes the choice.
/// </summary>
public sealed partial class SpaceChoiceBar : ViewModelComponent<SpaceChoiceViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the stack of things the back button closes.
	/// </summary>
	[Inject]
	public IBackNavigation BackNavigation { get; set; } = null!;
	#endregion

	#region Fields
	/// <summary>
	/// Makes the back button close the choice while the bar is shown.
	/// </summary>
	private IDisposable? backRegistration;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnInitialized()
	{
		base.OnInitialized();

		// The back button is pressed outside the Blazor dispatcher, so the view model is changed through it.
		backRegistration = BackNavigation.Register(() => _ = InvokeAsync(ViewModel.Close));
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			backRegistration?.Dispose();
		}

		base.Dispose(disposing);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "Not in a marked space".
	/// </summary>
	private void OnNotMarked() => ViewModel.Close();

	/// <summary>
	/// Handles "Confirm".
	/// </summary>
	/// <returns>A task that completes when the car was moved or the driver was told why not.</returns>
	private Task OnConfirmAsync() => ViewModel.ConfirmAsync();
	#endregion
}
