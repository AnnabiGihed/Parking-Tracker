using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using Pivot.Framework.Domain.Repositories;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the refresh runs of the server. Every run is loaded with its source fetches. Changes are staged and applied
///              when the unit of work saves; a run is never deleted, because the history shows every attempt.
/// </summary>
public interface IRefreshRunRepository : IAsyncCommandRepository<RefreshRun, RefreshRunId>
{
}
