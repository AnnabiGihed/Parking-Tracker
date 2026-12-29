namespace ParkingTracker.Application.Features.ParkingDetection.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Which family of reminders an alarm belongs to, so that cancelling one family leaves the other in place and each has
///              its own notification category.
/// </summary>
public enum ReminderGroup
{
	/// <summary>
	/// The reminders of the parking timer.
	/// </summary>
	Timer,

	/// <summary>
	/// The "move your car" alerts before the paid hours start.
	/// </summary>
	PaidHours,

	/// <summary>
	/// The reminders that the residents' card expires.
	/// </summary>
	CardExpiry,
}
