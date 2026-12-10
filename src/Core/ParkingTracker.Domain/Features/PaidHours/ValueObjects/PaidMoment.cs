namespace ParkingTracker.Domain.Features.PaidHours.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A moment in the next days, as a label needs it: how many days ahead, which weekday and which hour. It says nothing
///              about the language, so the Application layer writes it as "today", "tomorrow" or the name of the day.
/// </summary>
/// <param name="DaysAhead">0 for today, 1 for tomorrow, more for a later day.</param>
/// <param name="Day">The weekday.</param>
/// <param name="Hour">The hour as <c>HH:mm</c>.</param>
public sealed record PaidMoment(int DaysAhead, DayOfWeek Day, string Hour);
