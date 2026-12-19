namespace ParkingTracker.Backend.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What one clean-up deleted, for the log of the job.
/// </summary>
/// <param name="Counters">The counter rows deleted.</param>
/// <param name="Totals">The daily total rows deleted.</param>
public sealed record DeletedCounts(int Counters, int Totals);
