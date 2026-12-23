using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Administration;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads what the admin endpoints list, through no-tracking queries on the server context (architecture 5.5): the
///              refresh runs with their fetches, the dataset snapshots, the fetch samples of the source health and the failed runs
///              of the alerts, and whether the daily runs of the municipalities are complete for a date. The strongly typed identifiers and the value objects of the aggregates are converted in memory, after
///              the rows are read, so no conversion has to translate to SQL; every list is bounded by its filter or its limit.
/// </summary>
internal sealed class AdminReader : IAdminReader
{
	#region Fields
	/// <summary>
	/// The server database context; its queries are never tracked.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminReader"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public AdminReader(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IAdminReader Implementation
	/// <inheritdoc />
	public async Task<PagedResult<RunSummary>> ListRunsAsync(RunFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);
		var runs = dbContext.Set<RefreshRun>().AsNoTracking().AsQueryable();
		if (filter.Area is { } area)
		{
			runs = runs.Where(run => run.AreaCode == area);
		}

		if (filter.Status is { } status)
		{
			runs = runs.Where(run => run.Status == status);
		}

		if (filter.FromUtc is { } from)
		{
			runs = runs.Where(run => run.Period.StartedAtUtc >= from);
		}

		if (filter.ToUtc is { } to)
		{
			runs = runs.Where(run => run.Period.StartedAtUtc < to);
		}

		var total = await runs.CountAsync(cancellationToken).ConfigureAwait(false);
		var page = await runs
			.OrderByDescending(run => run.Period.StartedAtUtc)
			.ThenBy(run => run.Id)
			.Skip((filter.Page - 1) * filter.PageSize)
			.Take(filter.PageSize)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return new PagedResult<RunSummary>(page.Select(Summarize).ToList(), filter.Page, filter.PageSize, total);
	}

	/// <inheritdoc />
	public async Task<RunDetail?> FindRunAsync(Guid runId, CancellationToken cancellationToken = default)
	{
		var id = new RefreshRunId(runId);
		var run = await dbContext.Set<RefreshRun>()
			.AsNoTracking()
			.Include(candidate => candidate.Fetches)
			.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
			.ConfigureAwait(false);
		return run is null
			? null
			: new RunDetail(
				Summarize(run),
				run.Fetches
					.OrderBy(fetch => fetch.Source)
					.Select(fetch => new FetchSummary(
						fetch.Source,
						fetch.Outcome,
						fetch.Requests,
						fetch.Rows,
						fetch.Bytes,
						(int)fetch.Duration.TotalMilliseconds,
						fetch.FailureCode?.Value,
						fetch.FailureMessage,
						fetch.SnapshotId?.Value))
					.ToList());
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<DatasetSummary>> ListDatasetsAsync(DatasetFilter filter, int limit, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);
		var snapshots = dbContext.Set<DatasetSnapshot>().AsNoTracking().AsQueryable();
		if (filter.Area is { } area)
		{
			snapshots = snapshots.Where(snapshot => snapshot.AreaCode == area);
		}

		if (filter.Source is { } source)
		{
			snapshots = snapshots.Where(snapshot => snapshot.Source == source);
		}

		if (filter.Status is { } status)
		{
			snapshots = snapshots.Where(snapshot => snapshot.Status == status);
		}

		var found = await snapshots
			.OrderByDescending(snapshot => snapshot.FetchedAtUtc)
			.ThenBy(snapshot => snapshot.Id)
			.Take(limit)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return found
			.Select(snapshot => new DatasetSummary(
				snapshot.Id.Value,
				snapshot.AreaCode.Value,
				snapshot.Source,
				snapshot.Status,
				snapshot.RowCount,
				DateTime.SpecifyKind(snapshot.FetchedAtUtc, DateTimeKind.Utc),
				snapshot.RejectionCode?.Value))
			.ToList();
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<SourceFetchSample>> ListFetchSamplesAsync(DateTime sinceUtc, CancellationToken cancellationToken = default)
	{
		var fetches = await dbContext.Set<RefreshRun>()
			.AsNoTracking()
			.Where(run => run.Period.StartedAtUtc >= sinceUtc)
			.SelectMany(run => run.Fetches.Select(fetch => new { fetch.Source, fetch.Outcome, fetch.Duration }))
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return fetches
			.Select(fetch => new SourceFetchSample(fetch.Source, fetch.Outcome != StepOutcome.Failed, (int)fetch.Duration.TotalMilliseconds))
			.ToList();
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<RunSummary>> ListFailedRunsWithoutLaterSuccessAsync(DateTime sinceUtc, CancellationToken cancellationToken = default)
	{
		var failed = await dbContext.Set<RefreshRun>()
			.AsNoTracking()
			.Where(run => run.Status == RunStatus.Failed && run.Period.StartedAtUtc >= sinceUtc)
			.OrderByDescending(run => run.Period.StartedAtUtc)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		if (failed.Count == 0)
		{
			return [];
		}

		var succeeded = await dbContext.Set<RefreshRun>()
			.AsNoTracking()
			.Where(run => run.Status == RunStatus.Succeeded && run.Period.StartedAtUtc >= sinceUtc)
			.Select(run => new { run.AreaCode, run.Job, run.Period.StartedAtUtc })
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		return failed
			.Where(run => !succeeded.Any(later => later.AreaCode == run.AreaCode && later.Job == run.Job && later.StartedAtUtc > run.Period.StartedAtUtc))
			.Select(Summarize)
			.ToList();
	}

	/// <inheritdoc />
	public async Task<bool> AreAllMunicipalDailyRunsSucceededAsync(DateOnly scheduledForDate, CancellationToken cancellationToken = default)
	{
		var areas = await dbContext.Set<CoverageArea>()
			.AsNoTracking()
			.Where(area => area.Kind == AreaKind.Municipality)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);

		// The schedules are one JSON column, so the enabled ones are picked in memory, after the rows are read.
		var expected = areas
			.Where(area => area.Schedules.TryGetValue(RefreshJob.Daily, out var schedule) && schedule.Enabled)
			.Select(area => area.Code.Value)
			.ToList();
		if (expected.Count == 0)
		{
			return false;
		}

		var succeeded = await dbContext.Set<RefreshRun>()
			.AsNoTracking()
			.Where(run => run.Job == RefreshJob.Daily && run.Status == RunStatus.Succeeded && run.ScheduledForDate == scheduledForDate)
			.Select(run => run.AreaCode)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
		var succeededCodes = succeeded.Select(code => code.Value).ToHashSet(StringComparer.Ordinal);
		return expected.All(succeededCodes.Contains);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps a run to the line of the admin list.
	/// </summary>
	/// <param name="run">The run.</param>
	/// <returns>The summary, with the moments marked as UTC.</returns>
	private static RunSummary Summarize(RefreshRun run)
	{
		return new RunSummary(
			run.Id.Value,
			run.AreaCode.Value,
			run.Job,
			run.Trigger,
			run.Attempt,
			run.ScheduledForDate,
			run.Status,
			DateTime.SpecifyKind(run.Period.StartedAtUtc, DateTimeKind.Utc),
			run.Period.FinishedAtUtc is { } finished ? DateTime.SpecifyKind(finished, DateTimeKind.Utc) : null,
			run.FailureCode?.Value);
	}
	#endregion
}
