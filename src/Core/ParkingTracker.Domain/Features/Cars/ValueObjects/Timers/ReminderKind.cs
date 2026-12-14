namespace ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Which of the two reminders of the parking timer a notification is.
/// </summary>
public enum ReminderKind
{
	/// <summary>
	/// The reminder 10 minutes before the end.
	/// </summary>
	Warning,

	/// <summary>
	/// The reminder at the end.
	/// </summary>
	End,
}
