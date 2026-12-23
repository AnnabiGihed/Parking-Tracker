using Hangfire;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.RefreshJobs.Features.CitySectors;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.VehicleModels;

namespace ParkingTracker.RefreshJobs.Features.Scheduling;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps the job of an area to the recurring job that serves it. It serves the four jobs of the region (the daily one, the roadworks, the City sectors and the car models), the daily job of each
///              of the 19 municipalities and the City documents check of the City of Brussels; any other pair maps to nothing.
/// </summary>
public static class RecurringJobCatalog
{
	#region Static Instances
	/// <summary>
	/// The daily refresh of the region.
	/// </summary>
	private static readonly RecurringJobRegistration Region = new(
		RegionRefreshJob.RecurringJobId,
		(manager, cron, options) => manager.AddOrUpdate<RegionRefreshJob>(RegionRefreshJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), cron, options),
		(client, delay) => client.Schedule<RegionRefreshJob>(job => job.RunAsync(null, CancellationToken.None), delay));

	/// <summary>
	/// The hourly refresh of the works of the region.
	/// </summary>
	private static readonly RecurringJobRegistration Roadworks = new(
		RoadworksRefreshJob.RecurringJobId,
		(manager, cron, options) => manager.AddOrUpdate<RoadworksRefreshJob>(RoadworksRefreshJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), cron, options),
		(client, delay) => client.Schedule<RoadworksRefreshJob>(job => job.RunAsync(null, CancellationToken.None), delay));

	/// <summary>
	/// The monthly rebuild of the City sectors of the region.
	/// </summary>
	private static readonly RecurringJobRegistration CitySectors = new(
		CitySectorsRefreshJob.RecurringJobId,
		(manager, cron, options) => manager.AddOrUpdate<CitySectorsRefreshJob>(CitySectorsRefreshJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), cron, options),
		(client, delay) => client.Schedule<CitySectorsRefreshJob>(job => job.RunAsync(null, CancellationToken.None), delay));

	/// <summary>
	/// The monthly rebuild of the car models of the region.
	/// </summary>
	private static readonly RecurringJobRegistration VehicleModels = new(
		VehicleModelsRefreshJob.RecurringJobId,
		(manager, cron, options) => manager.AddOrUpdate<VehicleModelsRefreshJob>(VehicleModelsRefreshJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), cron, options),
		(client, delay) => client.Schedule<VehicleModelsRefreshJob>(job => job.RunAsync(null, CancellationToken.None), delay));

	/// <summary>
	/// The check of the City documents of the City of Brussels.
	/// </summary>
	private static readonly RecurringJobRegistration CityDocuments = new(
		CityDocumentsCheckJob.RecurringJobId,
		(manager, cron, options) => manager.AddOrUpdate<CityDocumentsCheckJob>(CityDocumentsCheckJob.RecurringJobId, job => job.RunAsync(null, CancellationToken.None), cron, options),
		(client, delay) => client.Schedule<CityDocumentsCheckJob>(job => job.RunAsync(null, CancellationToken.None), delay));
	#endregion

	#region Public Methods
	/// <summary>
	/// Finds the recurring job of a job of an area.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	/// <returns>The registration, or <see langword="null"/> when no job serves the pair.</returns>
	public static RecurringJobRegistration? Find(string areaCode, RefreshJob job)
	{
		if (string.Equals(areaCode, AreaCode.RegionValue, StringComparison.Ordinal))
		{
			return job switch
			{
				RefreshJob.Daily => Region,
				RefreshJob.Roadworks => Roadworks,
				RefreshJob.CitySectors => CitySectors,
				RefreshJob.VehicleModels => VehicleModels,
				_ => null,
			};
		}

		if (job == RefreshJob.CityDocuments)
		{
			return string.Equals(areaCode, CityDocumentsCheckJob.Area, StringComparison.Ordinal) ? CityDocuments : null;
		}

		return job == RefreshJob.Daily && AreaCode.Create(areaCode) is { IsSuccess: true } code && code.Value.NationalCode is not null
			? Municipality(code.Value.Value)
			: null;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the registration of the daily refresh of a municipality.
	/// </summary>
	/// <param name="areaCode">The code of the municipality.</param>
	/// <returns>The registration.</returns>
	private static RecurringJobRegistration Municipality(string areaCode)
	{
		var id = MunicipalityRefreshJob.RecurringJobIdOf(areaCode);
		return new RecurringJobRegistration(
			id,
			(manager, cron, options) => manager.AddOrUpdate<MunicipalityRefreshJob>(id, job => job.RunAsync(areaCode, null, CancellationToken.None), cron, options),
			(client, delay) => client.Schedule<MunicipalityRefreshJob>(job => job.RunAsync(areaCode, null, CancellationToken.None), delay));
	}
	#endregion
}
