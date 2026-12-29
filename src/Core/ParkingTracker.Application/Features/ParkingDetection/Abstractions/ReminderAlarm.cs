namespace ParkingTracker.Application.Features.ParkingDetection.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One reminder (of the parking timer, before the paid hours or of the card expiry) ready for an alarm: its id, its moment and its text, already written in the language
///              of the user when the reminder was planned.
/// </summary>
/// <param name="Id">The id of the notification and of its alarm.</param>
/// <param name="At">When to show it.</param>
/// <param name="Body">The text of the notification.</param>
/// <param name="Group">The family of the reminder.</param>
/// <param name="CarParkedAt">
/// When the car the reminder is about was parked, so that the reminder stays silent once that car is gone; <see langword="null"/> when it is
/// about no car.
/// </param>
public sealed record ReminderAlarm(int Id, DateTimeOffset At, string Body, ReminderGroup Group = ReminderGroup.Timer, DateTimeOffset? CarParkedAt = null);
