using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetFreshness;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetFreshnessQuery"/>: lists, for each area, the sources its refresh jobs publish with the freshness the
///              default policy gives them now. A source that was never published is listed as missing.
/// </summary>
public sealed class GetFreshnessQueryHandler : IQueryHandler<GetFreshnessQuery, IReadOnlyList<FreshnessEntry>>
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
	/// Initializes a new instance of the <see cref="GetFreshnessQueryHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="clock">The clock the freshness is measured at.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetFreshnessQueryHandler(ICoverageAreaRepository areas, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<FreshnessEntry>>> Handle(GetFreshnessQuery request, CancellationToken cancellationToken)
	{
		var now = clock.GetUtcNow();
		var entries = new List<FreshnessEntry>();
		foreach (var area in await areas.ListAsync(cancellationToken).ConfigureAwait(false))
		{
			var sources = area.Jobs
				.SelectMany(job => area.RequiredSourcesOf(job).Value)
				.Distinct()
				.Order();
			foreach (var source in sources)
			{
				var verifiedAt = area.Datasets.FirstOrDefault(dataset => dataset.Source == source)?.VerifiedAtUtc;
				entries.Add(new FreshnessEntry(area.Code, source, verifiedAt, area.GetFreshness(source, now, FreshnessPolicy.Default).Status));
			}
		}

		return entries;
	}
	#endregion
}
