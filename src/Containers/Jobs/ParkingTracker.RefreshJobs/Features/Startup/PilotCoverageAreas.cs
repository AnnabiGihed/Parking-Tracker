using ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;

namespace ParkingTracker.RefreshJobs.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The pilot coverage areas the jobs host seeds at start-up: the region and the City of Brussels, with the default
///              schedule of each of their jobs, in Europe/Brussels time. They are defaults: an area that exists keeps its
///              schedules, because the admin owns them from S6 pull request 10 on.
/// </summary>
public static class PilotCoverageAreas
{
	#region Properties
	/// <summary>
	/// Gets the seeds of the pilot areas.
	/// </summary>
	public static IReadOnlyList<CoverageAreaSeed> All { get; } =
	[
		new CoverageAreaSeed(
			AreaCode.RegionValue,
			AreaKind.Region,
			new Dictionary<RefreshJob, RefreshSchedule>
			{
				[RefreshJob.Daily] = Schedule("30 2 * * *"),
				[RefreshJob.Roadworks] = Schedule("10 * * * *"),
			}),
		new CoverageAreaSeed(
			CoverageArea.CityOfBrusselsCode,
			AreaKind.Municipality,
			new Dictionary<RefreshJob, RefreshSchedule>
			{
				[RefreshJob.Daily] = Schedule("45 2 * * *"),
				[RefreshJob.CityDocuments] = Schedule("20 */6 * * *"),
			}),
	];
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an enabled schedule from a cron expression that is known to be valid.
	/// </summary>
	/// <param name="cron">The cron expression.</param>
	/// <returns>The schedule.</returns>
	private static RefreshSchedule Schedule(string cron)
	{
		return RefreshSchedule.Create(cron, enabled: true).Value;
	}
	#endregion
}
