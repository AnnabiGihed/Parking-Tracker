using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Account;

namespace ParkingTracker.Shared.Features.Account.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The screen the app shows instead of the map while the phone holds no session (mandatory sign-in, stage S9): the app
///              name, why a sign-in is needed, "Continue with Google" (or "Try again" after a failure, with the reason in plain words,
///              among them that the app needs Google Play services) and a link to the privacy notice. It hands every tap to the
///              <see cref="SignInViewModel"/>; a successful sign-in is seen by the shell of the app, which swaps this screen for the map.
/// </summary>
public sealed partial class SignInScreen : ViewModelComponent<SignInViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles "Continue with Google" and "Try again".
	/// </summary>
	/// <returns>A task that completes when the attempt ended.</returns>
	private Task OnSignInAsync() => ViewModel.SignInAsync();

	/// <summary>
	/// Handles "Privacy notice".
	/// </summary>
	/// <returns>A task that completes when the browser was asked to open the notice.</returns>
	private Task OnPrivacyAsync() => ViewModel.OpenPrivacyNoticeAsync();
	#endregion
}
