namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the home screen widget in step with the parked car (ADR-0057). Callers ask for a new drawing when something they
///              changed can change the answer; sign-in, sign-out and a new plan of the alerts are followed without being asked.
/// </summary>
public interface ICarWidgetUpdater
{
	#region Methods
	/// <summary>
	/// Draws the widgets again from what is true now. A later request wins over an earlier one that still waits for an answer. A
	/// failure is logged and never reaches the caller.
	/// </summary>
	/// <param name="cancellationToken">Stops waiting; the drawing goes on.</param>
	/// <returns>A task that completes when the widgets show the answer to the latest request.</returns>
	/// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
	Task RefreshAsync(CancellationToken cancellationToken = default);
	#endregion
}
