namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Which time line the widget shows under the status.
/// </summary>
public enum CarWidgetTimeKind
{
	/// <summary>
	/// No time line.
	/// </summary>
	None,

	/// <summary>
	/// The end of the running parking timer.
	/// </summary>
	TimerUntil,

	/// <summary>
	/// The next start of the paid hours.
	/// </summary>
	PaidHoursStart,
}
