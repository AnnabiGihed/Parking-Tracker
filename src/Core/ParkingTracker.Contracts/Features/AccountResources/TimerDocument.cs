namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The timer of the parking session: when the paid time ends and how many minutes were asked for.
/// </summary>
/// <param name="End">When the parking time ends; after the parking moment.</param>
/// <param name="Minutes">The number of minutes the timer was started with, 5 to 1440.</param>
public sealed record TimerDocument(DateTimeOffset End, int Minutes);
