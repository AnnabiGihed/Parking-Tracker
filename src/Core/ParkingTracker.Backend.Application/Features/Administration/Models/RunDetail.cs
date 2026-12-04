namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One refresh run with the step of each source it fetched.
/// </summary>
/// <param name="Run">The run.</param>
/// <param name="Fetches">The steps of the run, ordered by source.</param>
public sealed record RunDetail(RunSummary Run, IReadOnlyList<FetchSummary> Fetches);
