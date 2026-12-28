using ParkingTracker.Application.Features.Cars.Services.Widget;

namespace ParkingTracker.Application.Features.Cars.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the home screen widgets of the parked car, which the host draws (ADR-0057).
/// </summary>
public interface IParkedCarWidget
{
	#region Properties
	/// <summary>
	/// Gets a value indicating whether at least one widget is on the home screen. Without one nothing is read, so that no request
	/// goes to the server.
	/// </summary>
	bool IsPlaced { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Draws every placed widget and asks to be drawn again at the next change; does nothing when none is placed.
	/// </summary>
	/// <param name="text">The words.</param>
	/// <param name="nextChange">The next moment the answer changes, or <see langword="null"/> to drop an earlier request.</param>
	void Show(CarWidgetText text, DateTimeOffset? nextChange);
	#endregion
}
