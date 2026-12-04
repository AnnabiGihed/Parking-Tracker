using ParkingTracker.Backend.Application.Features.Administration.Services;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.DataHealth.Queries.GetDataHealth;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetDataHealthQuery"/>: lists, area by area, the freshness of each source the area's jobs
///              need under the default policy, measured now, with the same rule the admin overview uses.
/// </summary>
public sealed class GetDataHealthQueryHandler : IQueryHandler<GetDataHealthQuery, IReadOnlyList<FreshnessEntry>>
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
	/// Initializes a new instance of the <see cref="GetDataHealthQueryHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="clock">The clock the freshness is measured at.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetDataHealthQueryHandler(ICoverageAreaRepository areas, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<FreshnessEntry>>> Handle(GetDataHealthQuery request, CancellationToken cancellationToken)
	{
		var now = clock.GetUtcNow();
		IReadOnlyList<FreshnessEntry> entries = (await areas.ListAsync(cancellationToken).ConfigureAwait(false))
			.SelectMany(area => FreshnessEntries.Of(area, now))
			.ToList();
		return Result.Success(entries);
	}
	#endregion
}
