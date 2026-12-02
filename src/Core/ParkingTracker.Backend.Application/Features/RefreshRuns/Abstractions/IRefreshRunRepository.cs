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
	#region Methods
	/// <summary>
	/// Lists the runs that are still running, with their source fetches, tracked so that the caller can change and save them.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the running runs; empty when none is running.</returns>
	Task<IReadOnlyList<RefreshRun>> ListRunningAsync(CancellationToken cancellationToken = default);
	#endregion
}
