namespace ParkingTracker.Application.Features.ParkingDetection.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Port to the "Physical activity" permission of the device (ADR-0033). With it the background service learns from the
///              phone's activity recognition when a car trip starts and keeps the GPS off until then; without it the service falls
///              back to a low-power position. Before Android 10 the permission is granted at install time.
/// </summary>
public interface IActivityRecognitionPermissions
{
	#region Methods
	/// <summary>
	/// Tells whether the user allowed the app to read the physical activity.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when the permission is granted.</returns>
	Task<bool> IsGrantedAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Tells whether the app asked for the permission before, in the system dialog, whatever the answer was.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when the question was shown at least once.</returns>
	Task<bool> WasAskedAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Asks the user to allow the physical activity, unless that is already the case; the system dialog is not shown again after
	/// the user refused twice.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with <see langword="true"/> when the permission is granted after the question.</returns>
	Task<bool> RequestAsync(CancellationToken cancellationToken = default);
	#endregion
}
