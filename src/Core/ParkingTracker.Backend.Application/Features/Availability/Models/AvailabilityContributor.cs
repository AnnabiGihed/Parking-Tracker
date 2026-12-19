namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What an event of an account is judged by (ADR-0045 sections 4 and 6): whether it consents to share, and the day it was created.
/// </summary>
/// <param name="Shares">Whether the account consents to share spot availability.</param>
/// <param name="CreatedOn">The day the account was created, in UTC.</param>
public sealed record AvailabilityContributor(bool Shares, DateOnly CreatedOn);
