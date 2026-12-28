namespace ParkingTracker.Domain.Features.Cards.ValueObjects.Expiry;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One reminder that the residents' card expires. It holds what the text needs, not the text, which the Application
///              layer writes in the language of the user when the reminder is scheduled.
/// </summary>
/// <param name="Id">The id of the notification and of its alarm.</param>
/// <param name="At">When to show it.</param>
/// <param name="ValidTo">The last valid day of the card.</param>
public sealed record CardExpiryReminder(int Id, DateTimeOffset At, DateOnly ValidTo);
