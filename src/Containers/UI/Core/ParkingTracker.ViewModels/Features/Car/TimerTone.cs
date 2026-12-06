namespace ParkingTracker.ViewModels.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How urgent the parking timer is, which colours the ring of the Car tab and its badge (ui-design.md section 5.3).
/// </summary>
public enum TimerTone
{
	/// <summary>
	/// More than 15 minutes are left.
	/// </summary>
	Calm,

	/// <summary>
	/// Less than 15 minutes are left.
	/// </summary>
	Warn,

	/// <summary>
	/// The time is over.
	/// </summary>
	Over,
}
