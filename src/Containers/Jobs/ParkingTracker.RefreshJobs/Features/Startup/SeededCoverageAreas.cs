using ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.RefreshJobs.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The coverage areas the jobs host seeds at start-up: the region, the City of Brussels and the 18 other municipalities,
///              with the default schedule of each of their jobs, in Europe/Brussels time. The municipalities run one after the other,
///              five minutes apart in national-code order from 02:50 to 04:15, so that two never hold their data in memory together
///              and the last ends before the deploy window closes. The two jobs that download the City's documents run on the first
///              of the month only, to send its website few requests, the sectors before the check (ADR-0052).
///              They are defaults: an area that exists keeps its schedules,
///              because the admin owns them from S6 pull request 10 on.
/// </summary>
public static class SeededCoverageAreas
{
	#region Properties
	/// <summary>
	/// Gets the seeds of the areas.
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
				[RefreshJob.CitySectors] = Schedule("30 4 1 * *"),
				[RefreshJob.VehicleModels] = Schedule("15 6 1 * *"),
			}),
		new CoverageAreaSeed(
			CoverageArea.CityOfBrusselsCode,
			AreaKind.Municipality,
			new Dictionary<RefreshJob, RefreshSchedule>
			{
				[RefreshJob.Daily] = Schedule("45 2 * * *"),
				[RefreshJob.CityDocuments] = Schedule("20 6 1 * *"),
			}),
		Municipality("anderlecht", "50 2 * * *"),
		Municipality("auderghem", "55 2 * * *"),
		Municipality("berchem", "0 3 * * *"),
		Municipality("etterbeek", "5 3 * * *"),
		Municipality("evere", "10 3 * * *"),
		Municipality("forest", "15 3 * * *"),
		Municipality("ganshoren", "20 3 * * *"),
		Municipality("ixelles", "25 3 * * *"),
		Municipality("jette", "30 3 * * *"),
		Municipality("koekelberg", "35 3 * * *"),
		Municipality("molenbeek", "40 3 * * *"),
		Municipality("saint-gilles", "45 3 * * *"),
		Municipality("saint-josse", "50 3 * * *"),
		Municipality("schaerbeek", "55 3 * * *"),
		Municipality("uccle", "0 4 * * *"),
		Municipality("watermael", "5 4 * * *"),
		Municipality("woluwe-lambert", "10 4 * * *"),
		Municipality("woluwe-pierre", "15 4 * * *"),
	];
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the seed of a municipality other than Bruxelles: its daily refresh only.
	/// </summary>
	/// <param name="code">The area code of the municipality.</param>
	/// <param name="dailyCron">The cron expression of the daily refresh.</param>
	/// <returns>The seed.</returns>
	private static CoverageAreaSeed Municipality(string code, string dailyCron)
	{
		return new CoverageAreaSeed(
			code,
			AreaKind.Municipality,
			new Dictionary<RefreshJob, RefreshSchedule> { [RefreshJob.Daily] = Schedule(dailyCron) });
	}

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
