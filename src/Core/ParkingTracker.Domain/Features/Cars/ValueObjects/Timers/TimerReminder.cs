namespace ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : One notification of the parking timer, to be shown at a given moment. The ids are the ones of the first version of
///              the app, so that a reminder scheduled by an older build is replaced instead of shown twice. It holds what the text
///              needs, not the text, which the Application layer writes in the language of the user when the reminder is scheduled.
/// </summary>
/// <param name="Id">The id of the notification and of its alarm: <see cref="ParkingTimer.WarningId"/> or <see cref="ParkingTimer.EndId"/>.</param>
/// <param name="At">When to show it.</param>
/// <param name="Kind">Which reminder it is.</param>
/// <param name="TimeLeft">The time left when it is shown; zero for <see cref="ReminderKind.End"/>.</param>
/// <param name="Street">Where the car stands, trimmed; empty when it is not known.</param>
public sealed record TimerReminder(int Id, DateTimeOffset At, ReminderKind Kind, TimeSpan TimeLeft, string Street);
