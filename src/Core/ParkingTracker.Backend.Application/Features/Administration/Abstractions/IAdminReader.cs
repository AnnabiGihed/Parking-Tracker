using ParkingTracker.Backend.Application.Features.Administration.Models;

namespace ParkingTracker.Backend.Application.Features.Administration.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that reads what the admin endpoints list (architecture 5.5): the refresh runs with their fetches, the dataset
///              snapshots, the raw fetch samples of the source health and the failed runs of the alerts. Every read goes through a
///              no-tracking query, so a read never stages a change that a later save could write. Writes go through the aggregates
///              and their repositories, never through this port.
/// </summary>
public interface IAdminReader
{
	#region Methods
	/// <summary>
	/// Lists one page of the refresh runs, newest first.
	/// </summary>
	/// <param name="filter">What the list is narrowed to, and the page.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the page.</returns>
	Task<PagedResult<RunSummary>> ListRunsAsync(RunFilter filter, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds a refresh run with the step of each of its sources.
	/// </summary>
	/// <param name="runId">The identifier of the run.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the run, or <see langword="null"/> when there is none.</returns>
	Task<RunDetail?> FindRunAsync(Guid runId, CancellationToken cancellationToken = default);

	/// <summary>
	/// Lists dataset snapshots, newest first.
	/// </summary>
	/// <param name="filter">What the list is narrowed to.</param>
	/// <param name="limit">The most snapshots to list.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the snapshots.</returns>
	Task<IReadOnlyList<DatasetSummary>> ListDatasetsAsync(DatasetFilter filter, int limit, CancellationToken cancellationToken = default);

	/// <summary>
	/// Lists the outcome and duration of every fetch of the runs that started since a moment.
	/// </summary>
	/// <param name="sinceUtc">The earliest start of a run, in UTC.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with one sample per fetch.</returns>
	Task<IReadOnlyList<SourceFetchSample>> ListFetchSamplesAsync(DateTime sinceUtc, CancellationToken cancellationToken = default);

	/// <summary>
	/// Lists the runs that failed since a moment and have no later succeeded run of the same area and job, newest first.
	/// </summary>
	/// <param name="sinceUtc">The earliest start of a failed run, in UTC.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the runs.</returns>
	Task<IReadOnlyList<RunSummary>> ListFailedRunsWithoutLaterSuccessAsync(DateTime sinceUtc, CancellationToken cancellationToken = default);
	#endregion
}
