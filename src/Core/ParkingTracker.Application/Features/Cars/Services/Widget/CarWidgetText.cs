namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The words of one drawing of the home screen widget, ready for the host to put on screen (ADR-0057).
/// </summary>
/// <param name="Street">The street line; empty when there is none.</param>
/// <param name="Status">The status or message line; never empty.</param>
/// <param name="Time">The time line; empty when there is none.</param>
/// <param name="Description">The whole widget in one sentence sequence, for a screen reader.</param>
public sealed record CarWidgetText(string Street, string Status, string Time, string Description);
