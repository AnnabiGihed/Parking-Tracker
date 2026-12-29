namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How much the daily clean-up of the account resources removed; only counts, nothing of an account.
/// </summary>
/// <param name="DeletedSessions">The forgotten parking sessions that were deleted.</param>
/// <param name="DeletedShareCodes">The number of expired share codes deleted.</param>
public sealed record CleanUpAccountResourcesResponse(int DeletedSessions, int DeletedShareCodes = 0);
