namespace ParkingTracker.Application.Features.ParkingDetection.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One reminder of the parking timer ready for an alarm: its id, its moment and its text, already written in the language
///              of the user when the reminder was planned.
/// </summary>
/// <param name="Id">The id of the notification and of its alarm.</param>
/// <param name="At">When to show it.</param>
/// <param name="Body">The text of the notification.</param>
public sealed record ReminderAlarm(int Id, DateTimeOffset At, string Body);
