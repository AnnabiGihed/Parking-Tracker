namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads what the home screen widget has to say (ADR-0057).
/// </summary>
public interface ICarWidgetReader
{
	#region Methods
	/// <summary>
	/// Reads the parked car, the running timer and the decision for the place of the car. It stores nothing and logs no street or
	/// position. A failure gives <see cref="CarWidgetState.Unavailable"/>, never "free".
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the content.</returns>
	/// <exception cref="OperationCanceledException">The read was cancelled.</exception>
	Task<CarWidgetContent> ReadAsync(CancellationToken cancellationToken = default);
	#endregion
}
