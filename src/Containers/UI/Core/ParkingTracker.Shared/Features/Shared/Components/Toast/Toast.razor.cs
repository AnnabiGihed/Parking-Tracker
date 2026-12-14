using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.Shared.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Shows the short message of the <see cref="ToastViewModel"/> just above the tab bar. The view model hides it
///              after a few seconds. A message with an action, such as "Undo", also shows its button.
/// </summary>
public sealed partial class Toast : ViewModelComponent<ToastViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles the button of the action of the message.
	/// </summary>
	/// <returns>A task that completes when the action has run.</returns>
	private Task OnActionAsync() => ViewModel.RunActionAsync();
	#endregion
}
