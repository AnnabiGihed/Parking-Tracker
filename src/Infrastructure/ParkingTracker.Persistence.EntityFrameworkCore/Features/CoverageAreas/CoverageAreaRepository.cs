using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Repositories;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The repository of the coverage areas on PostgreSQL. Every read loads the published datasets with the area, because
///              the area decides over them; the code is looked up through its unique index. Changes are staged in the context and
///              applied by the unit of work.
/// </summary>
internal sealed class CoverageAreaRepository : BaseAsyncCommandRepository<CoverageArea, CoverageAreaId>, ICoverageAreaRepository
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CoverageAreaRepository"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public CoverageAreaRepository(DbContext dbContext)
		: base(dbContext)
	{
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public override Task<CoverageArea?> FindByIdAsync(CoverageAreaId id, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		return Areas().FirstOrDefaultAsync(area => area.Id == id, ct);
	}

	/// <inheritdoc />
	public Task<CoverageArea?> FindByCodeAsync(AreaCode code, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(code);
		return Areas().FirstOrDefaultAsync(area => area.Code == code, cancellationToken);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<CoverageArea>> ListAsync(CancellationToken cancellationToken = default)
	{
		return await Areas().AsNoTracking().OrderBy(area => area.Code).ToListAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a query over the areas that loads their datasets.
	/// </summary>
	/// <returns>The query.</returns>
	private IQueryable<CoverageArea> Areas() => DbContext.Set<CoverageArea>().Include(area => area.Datasets);
	#endregion
}
