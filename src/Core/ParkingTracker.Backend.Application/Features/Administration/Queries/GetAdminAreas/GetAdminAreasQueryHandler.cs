using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Backend.Application.Features.Administration.Services;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetAdminAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetAdminAreasQuery"/>: lists every area, ordered by code, with the schedule of each job that has
///              one and the freshness of each source under the default policy, measured now.
/// </summary>
public sealed class GetAdminAreasQueryHandler : IQueryHandler<GetAdminAreasQuery, IReadOnlyList<AdminAreaView>>
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// The clock the freshness is measured at.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetAdminAreasQueryHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="clock">The clock the freshness is measured at.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetAdminAreasQueryHandler(ICoverageAreaRepository areas, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<AdminAreaView>>> Handle(GetAdminAreasQuery request, CancellationToken cancellationToken)
	{
		var now = clock.GetUtcNow();
		IReadOnlyList<AdminAreaView> views = (await areas.ListAsync(cancellationToken).ConfigureAwait(false))
			.Select(area => new AdminAreaView(
				area.Code.Value,
				area.Kind,
				area.Schedules
					.OrderBy(entry => entry.Key)
					.Select(entry => new AdminScheduleView(entry.Key, entry.Value.CronExpression, entry.Value.Enabled))
					.ToList(),
				FreshnessEntries.Of(area, now)))
			.ToList();
		return Result.Success(views);
	}
	#endregion
}
