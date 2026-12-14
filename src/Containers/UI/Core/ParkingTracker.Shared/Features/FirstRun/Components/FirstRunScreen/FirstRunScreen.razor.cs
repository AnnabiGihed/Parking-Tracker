using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.FirstRun;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.Shared.Features.FirstRun.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The full-screen first-run flow (ui-design.md section 5.1, screens 2 to 4), which the shell shows after the sign-in and
///              before the tabs: Welcome with four benefits, Location with the steps Android shows, and the residents' card on the
///              <c>CardForm</c> with "Start parking". A three-dot indicator shows the step. It renders the
///              <see cref="FirstRunViewModel"/>, which holds the steps, and ends the flow when the card was saved or the user has none.
/// </summary>
public sealed partial class FirstRunScreen : ViewModelComponent<FirstRunViewModel>
{
	#region Properties
	/// <summary>
	/// Gets the accessible name of the step indicator.
	/// </summary>
	private string StepLabel => ResourceText.Format(WelcomeTexts.StepOfCount, (int)ViewModel.Step, FirstRunViewModel.StepCount);
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles "Back" of the header.
	/// </summary>
	/// <returns>A task that completes when the step before is shown.</returns>
	private Task OnBackAsync() => ViewModel.BackAsync();

	/// <summary>
	/// Handles "Skip" of the first step.
	/// </summary>
	/// <returns>A task that completes when the card step is shown.</returns>
	private Task OnSkipAsync() => ViewModel.SkipAsync();

	/// <summary>
	/// Handles "Next" of the first step.
	/// </summary>
	/// <returns>A task that completes when the next step is shown.</returns>
	private Task OnNextAsync() => ViewModel.NextAsync();

	/// <summary>
	/// Handles "Allow location".
	/// </summary>
	/// <returns>A task that completes when the request was handled.</returns>
	private Task OnAllowAsync() => ViewModel.AllowLocationAsync();

	/// <summary>
	/// Handles "Not now" of the location step.
	/// </summary>
	/// <returns>A task that completes when the card step is shown.</returns>
	private Task OnNotNowAsync() => ViewModel.NotNowAsync();

	/// <summary>
	/// Handles "Start parking": the card was saved, so the flow ends.
	/// </summary>
	/// <returns>A task that completes when the flow ended.</returns>
	private Task OnCardSavedAsync() => ViewModel.FinishAsync();

	/// <summary>
	/// Handles "I don't have a card": the flow ends without a card, and the app answers for everyone.
	/// </summary>
	/// <returns>A task that completes when the flow ended.</returns>
	private Task OnNoCardAsync() => ViewModel.FinishAsync();
	#endregion
}
