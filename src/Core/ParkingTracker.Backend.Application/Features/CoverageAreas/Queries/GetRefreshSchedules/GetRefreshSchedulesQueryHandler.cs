using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Queries.GetRefreshSchedules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetRefreshSchedulesQuery"/>: lists the schedule of every job of every area, ordered by area code.
/// </summary>
public sealed class GetRefreshSchedulesQueryHandler : IQueryHandler<GetRefreshSchedulesQuery, IReadOnlyList<RefreshScheduleEntry>>
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetRefreshSchedulesQueryHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <exception cref="ArgumentNullException"><paramref name="areas"/> is <see langword="null"/>.</exception>
	public GetRefreshSchedulesQueryHandler(ICoverageAreaRepository areas)
	{
		ArgumentNullException.ThrowIfNull(areas);
		this.areas = areas;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<RefreshScheduleEntry>>> Handle(GetRefreshSchedulesQuery request, CancellationToken cancellationToken)
	{
		var listed = await areas.ListAsync(cancellationToken).ConfigureAwait(false);
		IReadOnlyList<RefreshScheduleEntry> entries = listed
			.SelectMany(area => area.Schedules.Select(entry => new RefreshScheduleEntry(area.Code.Value, entry.Key, entry.Value.CronExpression, entry.Value.Enabled)))
			.OrderBy(entry => entry.AreaCode, StringComparer.Ordinal)
			.ThenBy(entry => entry.Job)
			.ToList();
		return Result.Success(entries);
	}
	#endregion
}
