namespace ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One "move your car" alert, to be shown before a start of the paid hours. It holds what the text needs, not the text,
///              which the Application layer writes in the language of the user when the alert is scheduled.
/// </summary>
/// <param name="Id">The id of the notification and of its alarm, from <see cref="MoveCarPlan.FirstId"/> on.</param>
/// <param name="At">When to show it.</param>
/// <param name="Start">When the paid hours start.</param>
/// <param name="Kind">What the driver has to do.</param>
/// <param name="Street">Where the car stands, trimmed; empty when it is not known.</param>
public sealed record MoveCarReminder(int Id, DateTimeOffset At, DateTimeOffset Start, MoveCarKind Kind, string Street);
