using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.ParkingDetection;

namespace ParkingTracker.Shared.Features.ParkingDetection.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The detection diagnostics view of the Account tab (T9, ADR-0046): the switch that starts the recording, the state now and
///              the recorded events, newest first, with a button to empty them. It draws what the <see cref="DetectionDiagnosticsViewModel"/>
///              holds and shows no position. The Account tab pushes it under a back header.
/// </summary>
public sealed partial class DetectionDiagnosticsView : ViewModelComponent<DetectionDiagnosticsViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles the switch.
	/// </summary>
	/// <param name="enabled">The new state of the switch.</param>
	private void OnEnabledChanged(bool enabled) => ViewModel.SetEnabled(enabled);

	/// <summary>
	/// Handles the button that empties the list.
	/// </summary>
	private void OnClear() => ViewModel.Clear();
	#endregion
}
