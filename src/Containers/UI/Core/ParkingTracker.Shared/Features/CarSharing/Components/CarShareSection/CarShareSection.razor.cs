using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.CarSharing;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.Shared.Features.CarSharing.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The "Shared car" section of the Account tab and its sheet (ADR-0058).
/// </summary>
public sealed partial class CarShareSection : ViewModelComponent<CarShareViewModel>
{
	#region Fields
	/// <summary>
	/// What is typed in the code field.
	/// </summary>
	private string typed = string.Empty;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the title of the open sheet.
	/// </summary>
	private string SheetTitle => ViewModel.Step switch
	{
		CarShareStep.ConfirmJoin => CarShareTexts.JoinTitle,
		CarShareStep.ConfirmClearCar => CarShareTexts.ClearTitle,
		CarShareStep.ConfirmStop => CarShareTexts.StopTitle,
		_ => CarShareTexts.EnterTitle,
	};

	/// <summary>
	/// Gets the label of the button that goes on.
	/// </summary>
	private string ConfirmText => ViewModel.Step switch
	{
		CarShareStep.ConfirmJoin => CarShareTexts.JoinConfirm,
		CarShareStep.ConfirmClearCar => CarShareTexts.ClearConfirm,
		CarShareStep.ConfirmStop => CarShareTexts.StopButton,
		_ => CarShareTexts.Continue,
	};
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override Task OnInitializedAsync() => ViewModel.LoadAsync();
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			// The code is shown on this screen only.
			ViewModel.LeaveScreen();
		}

		base.Dispose(disposing);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Asks for a code.
	/// </summary>
	/// <returns>A task that completes when done.</returns>
	private Task OnShareAsync() => ViewModel.ShareAsync();

	/// <summary>
	/// Opens the sheet for a code, with an empty field.
	/// </summary>
	private void OnEnter()
	{
		typed = string.Empty;
		ViewModel.OpenJoin();
	}

	/// <summary>
	/// Asks to confirm stopping.
	/// </summary>
	private void OnAskStop() => ViewModel.AskStop();

	/// <summary>
	/// Reads the sharing again.
	/// </summary>
	/// <returns>A task that completes when done.</returns>
	private Task OnCheckAsync() => ViewModel.LoadAsync();

	/// <summary>
	/// Closes the sheet.
	/// </summary>
	private void OnCancel() => ViewModel.Close();

	/// <summary>
	/// Goes on with the open sheet.
	/// </summary>
	/// <returns>A task that completes when done.</returns>
	private Task OnConfirmAsync()
	{
		switch (ViewModel.Step)
		{
			case CarShareStep.EnterCode:
				ViewModel.SubmitCode(typed);
				return Task.CompletedTask;
			case CarShareStep.ConfirmJoin:
				return ViewModel.ConfirmJoinAsync();
			case CarShareStep.ConfirmClearCar:
				return ViewModel.ClearCarAndJoinAsync();
			default:
				return ViewModel.ConfirmStopAsync();
		}
	}
	#endregion
}
