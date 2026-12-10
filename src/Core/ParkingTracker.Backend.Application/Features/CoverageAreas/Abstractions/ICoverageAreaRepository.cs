using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Domain.Repositories;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the coverage areas of the server. Every area is loaded with its published datasets, because the area decides
///              over them. Changes are staged and applied when the unit of work saves.
/// </summary>
public interface ICoverageAreaRepository : IAsyncCommandRepository<CoverageArea, CoverageAreaId>
{
	#region Methods
	/// <summary>
	/// Finds the area with a code, through the unique index on the code.
	/// </summary>
	/// <param name="code">The code of the area.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the area and its datasets, or <see langword="null"/> when there is none.</returns>
	Task<CoverageArea?> FindByCodeAsync(AreaCode code, CancellationToken cancellationToken = default);

	/// <summary>
	/// Lists every area with its published datasets for a read: the areas are not tracked, so a caller that only evaluates their
	/// freshness neither pays for change tracking nor can save a change by accident.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the areas ordered by code; empty when none was created yet.</returns>
	Task<IReadOnlyList<CoverageArea>> ListAsync(CancellationToken cancellationToken = default);
	#endregion
}
