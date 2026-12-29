namespace ParkingTracker.ViewModels.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to what the phone asked of the app when it was opened: the "Start timer" and "Choose space" actions of the
///              parking alert (ui-design.md screen 20) and the tap on the home screen widget (ADR-0057). The host reads the intent of the launch or of a new tap and records the request here; the
///              screen takes it when it is ready, which may be later than the intent when the sign-in or the first-run flow comes first.
/// </summary>
public interface ILaunchRequests
{
	#region Events
	/// <summary>
	/// Occurs when the phone asked to open the timer while the app already runs.
	/// </summary>
	event EventHandler? TimerRequested;

	/// <summary>
	/// Occurs when the phone asked to choose the parking space while the app already runs.
	/// </summary>
	event EventHandler? SpaceChoiceRequested;

	/// <summary>
	/// Occurs when the phone asked to show the Car tab while the app already runs.
	/// </summary>
	event EventHandler? CarRequested;
	#endregion

	#region Methods
	/// <summary>
	/// Takes the pending request to open the timer.
	/// </summary>
	/// <returns><see langword="true"/> once for each request; <see langword="false"/> when none is pending.</returns>
	bool TakeTimerRequest();

	/// <summary>
	/// Takes the pending request to choose the parking space.
	/// </summary>
	/// <returns><see langword="true"/> once for each request; <see langword="false"/> when none is pending.</returns>
	bool TakeSpaceChoiceRequest();

	/// <summary>
	/// Takes the pending request to show the Car tab.
	/// </summary>
	/// <returns><see langword="true"/> once for each request; <see langword="false"/> when none is pending.</returns>
	bool TakeCarRequest();
	#endregion
}
