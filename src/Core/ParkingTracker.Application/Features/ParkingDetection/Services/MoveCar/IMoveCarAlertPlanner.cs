using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the "move your car" alerts before the paid hours in step with the parked car (ADR-0056). A later call always
///              wins over an earlier one that is still waiting for an answer. No call fails: a failure is logged and the caller goes
///              on; only a cancellation is rethrown.
/// </summary>
public interface IMoveCarAlertPlanner
{
	#region Properties
	/// <summary>
	/// Gets the plan of the alerts now scheduled, or <see langword="null"/> when none is known. It is kept in memory only.
	/// </summary>
	MoveCarPlan? CurrentPlan { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Plans for a new or changed car from the answer at hand: removes the old alerts first.
	/// </summary>
	/// <param name="car">The car that was saved.</param>
	/// <param name="decision">The answer for its place.</param>
	/// <param name="cancellationToken">Cancels the planning.</param>
	/// <returns>A task that completes when the alerts are planned or removed.</returns>
	/// <exception cref="OperationCanceledException">The planning was cancelled.</exception>
	Task PlanAsync(ParkedCar car, SpotDecision decision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Plans again for a car the user changed: removes the old alerts first, then asks for the answer of its place.
	/// </summary>
	/// <param name="car">The car as it is saved now.</param>
	/// <param name="cancellationToken">Cancels the planning.</param>
	/// <returns>A task that completes when the alerts are planned or removed.</returns>
	/// <exception cref="OperationCanceledException">The planning was cancelled.</exception>
	Task ReplanAsync(ParkedCar car, CancellationToken cancellationToken = default);

	/// <summary>
	/// Plans again for the saved car. Without a car, or for a car in a car park, the alerts are removed. When the car or the answer
	/// cannot be read, the alerts of the same car stay.
	/// </summary>
	/// <param name="cancellationToken">Cancels the planning.</param>
	/// <returns>A task that completes when the refresh ended.</returns>
	/// <exception cref="OperationCanceledException">The refresh was cancelled.</exception>
	Task RefreshAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Removes the alerts.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the alarms are cancelled.</returns>
	/// <exception cref="OperationCanceledException">The request was cancelled.</exception>
	Task CancelAsync(CancellationToken cancellationToken = default);
	#endregion

	#region Events
	/// <summary>
	/// Occurs, on any thread, when <see cref="CurrentPlan"/> changed.
	/// </summary>
	event EventHandler? Changed;
	#endregion
}
