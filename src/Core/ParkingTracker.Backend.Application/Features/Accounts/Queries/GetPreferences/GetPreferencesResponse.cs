namespace ParkingTracker.Backend.Application.Features.Accounts.Queries.GetPreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of an account as they are stored.
/// </summary>
/// <param name="Language">The two-letter code of the stored language, or <see langword="null"/> when nothing is stored.</param>
public sealed record GetPreferencesResponse(string? Language);
