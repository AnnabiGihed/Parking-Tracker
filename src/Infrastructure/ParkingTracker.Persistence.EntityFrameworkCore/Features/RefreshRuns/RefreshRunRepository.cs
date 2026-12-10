using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Repositories;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.RefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The repository of the refresh runs on PostgreSQL. Every read loads the source fetches with the run, because the run
///              decides over them. Changes are staged in the context and applied by the unit of work.
/// </summary>
internal sealed class RefreshRunRepository : BaseAsyncCommandRepository<RefreshRun, RefreshRunId>, IRefreshRunRepository
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRunRepository"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public RefreshRunRepository(DbContext dbContext)
		: base(dbContext)
	{
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public override Task<RefreshRun?> FindByIdAsync(RefreshRunId id, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		return DbContext.Set<RefreshRun>().Include(run => run.Fetches).FirstOrDefaultAsync(run => run.Id == id, ct);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<RefreshRun>> ListRunningAsync(CancellationToken cancellationToken = default)
	{
		return await DbContext.Set<RefreshRun>()
			.Include(run => run.Fetches)
			.Where(run => run.Status == RunStatus.Running)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<RefreshRun>> ListRunningAsync(AreaCode area, RefreshJob job, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(area);
		return await DbContext.Set<RefreshRun>()
			.Include(run => run.Fetches)
			.Where(run => run.AreaCode == area && run.Job == job && run.Status == RunStatus.Running)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task<RefreshRun?> FindLatestAsync(AreaCode area, RefreshJob job, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(area);
		return DbContext.Set<RefreshRun>()
			.Include(run => run.Fetches)
			.Where(run => run.AreaCode == area && run.Job == job)
			.OrderByDescending(run => run.Period.StartedAtUtc)
			.FirstOrDefaultAsync(cancellationToken);
	}
	#endregion
}
