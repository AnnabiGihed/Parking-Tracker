using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.Administration.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Lists the freshness of every source an area publishes under the default policy, for the admin overview and the
///              alerts. A source that was never published is listed as missing, like in the freshness report of the data endpoints.
/// </summary>
internal static class FreshnessEntries
{
	#region Public Methods
	/// <summary>
	/// Lists the freshness of each source of an area, ordered by source.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <param name="now">The moment the freshness is measured at.</param>
	/// <returns>One entry per source.</returns>
	public static IReadOnlyList<FreshnessEntry> Of(CoverageArea area, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(area);
		return area.Jobs
			.SelectMany(job => area.RequiredSourcesOf(job).Value)
			.Distinct()
			.Order()
			.Select(source => new FreshnessEntry(
				area.Code,
				source,
				area.Datasets.FirstOrDefault(dataset => dataset.Source == source)?.VerifiedAtUtc,
				area.GetFreshness(source, now, FreshnessPolicy.Default).Status))
			.ToList();
	}
	#endregion
}
