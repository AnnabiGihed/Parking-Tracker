using Hangfire;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.RefreshJobs.Features.Refresh;

namespace ParkingTracker.RefreshJobs.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps the job of an area to the recurring job that serves it. This pull request serves the two jobs of the region; any
///              other pair, such as a municipality or the City documents, is served by a later pull request and maps to nothing.
/// </summary>
public static class RecurringJobCatalog
{
	#region Static Instances
	/// <summary>
	/// The daily refresh of the region.
	/// </summary>
	private static readonly RecurringJobRegistration Region = new(
		RegionRefreshJob.RecurringJobId,
		(manager, cron, options) => manager.AddOrUpdate<RegionRefreshJob>(RegionRefreshJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), cron, options));

	/// <summary>
	/// The hourly refresh of the works of the region.
	/// </summary>
	private static readonly RecurringJobRegistration Roadworks = new(
		RoadworksRefreshJob.RecurringJobId,
		(manager, cron, options) => manager.AddOrUpdate<RoadworksRefreshJob>(RoadworksRefreshJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), cron, options));
	#endregion

	#region Public Methods
	/// <summary>
	/// Finds the recurring job of a job of an area.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	/// <returns>The registration, or <see langword="null"/> when a later pull request serves the pair.</returns>
	public static RecurringJobRegistration? Find(string areaCode, RefreshJob job)
	{
		if (!string.Equals(areaCode, AreaCode.RegionValue, StringComparison.Ordinal))
		{
			return null;
		}

		return job switch
		{
			RefreshJob.Daily => Region,
			RefreshJob.Roadworks => Roadworks,
			_ => null,
		};
	}
	#endregion
}
