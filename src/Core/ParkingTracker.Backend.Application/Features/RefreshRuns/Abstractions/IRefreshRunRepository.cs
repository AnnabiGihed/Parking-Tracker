using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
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

	/// <summary>
	/// Lists the runs of a job of an area that are still running, tracked so that a caller can abandon them.
	/// </summary>
	/// <param name="area">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the running runs; empty when none is running.</returns>
	Task<IReadOnlyList<RefreshRun>> ListRunningAsync(AreaCode area, RefreshJob job, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the run of a job of an area that started last, with its source fetches, tracked so that the caller can save a change.
	/// </summary>
	/// <param name="area">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the newest run, or <see langword="null"/> when the job never ran.</returns>
	Task<RefreshRun?> FindLatestAsync(AreaCode area, RefreshJob job, CancellationToken cancellationToken = default);
	#endregion
}
