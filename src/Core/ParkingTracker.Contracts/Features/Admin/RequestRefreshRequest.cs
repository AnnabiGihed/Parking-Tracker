namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The body of a refresh request: the identifier the caller chose, so a repeat of the same request starts nothing a second time, and the job to run now.
/// </summary>
/// <param name="RequestId">The identifier the caller chose for this request; a repeat carries the same one.</param>
/// <param name="Job">The job to run: Daily, Roadworks, CityDocuments, CitySectors or VehicleModels.</param>
public sealed record RequestRefreshRequest(Guid RequestId, string Job);
