using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The admin endpoints of the API as the pages use them. Every method returns a Pivot <see cref="Result"/>: a status or a
///              network failure is a failure with one of the <see cref="AdminApiErrors"/>, never an exception, so a page shows an error
///              notice instead of failing. The calls carry the bearer token of the signed-in admin session.
/// </summary>
public interface IAdminApiClient
{
	#region Methods
	/// <summary>
	/// Lists the areas with their schedules and the freshness of their sources.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The areas, or the failure.</returns>
	Task<Result<AdminAreasResponse>> GetAreasAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Lists the open alerts.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The alerts, or the failure.</returns>
	Task<Result<AdminAlertsResponse>> GetAlertsAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Lists one page of the refresh runs.
	/// </summary>
	/// <param name="filter">The filters and the page.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The page, or the failure.</returns>
	Task<Result<RefreshRunsResponse>> GetRunsAsync(RunFilter filter, CancellationToken cancellationToken);

	/// <summary>
	/// Reads one refresh run with the fetches of its sources.
	/// </summary>
	/// <param name="id">The identifier of the run.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The run, or the failure; <see cref="AdminApiErrors.NotFoundCode"/> for an unknown run.</returns>
	Task<Result<RefreshRunDetailResponse>> GetRunAsync(Guid id, CancellationToken cancellationToken);

	/// <summary>
	/// Lists the dataset snapshots.
	/// </summary>
	/// <param name="filter">The filters.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The snapshots, or the failure.</returns>
	Task<Result<DatasetSnapshotsResponse>> GetDatasetsAsync(DatasetFilter filter, CancellationToken cancellationToken);

	/// <summary>
	/// Approves a rejected snapshot, which its area then publishes.
	/// </summary>
	/// <param name="id">The identifier of the snapshot.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>Success, or the failure; <see cref="AdminApiErrors.ConflictCode"/> for a snapshot that is not rejected.</returns>
	Task<Result> ApproveDatasetAsync(Guid id, CancellationToken cancellationToken);

	/// <summary>
	/// Discards a rejected snapshot with its rows.
	/// </summary>
	/// <param name="id">The identifier of the snapshot.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>Success, or the failure; <see cref="AdminApiErrors.ConflictCode"/> for a snapshot that is not rejected.</returns>
	Task<Result> DiscardDatasetAsync(Guid id, CancellationToken cancellationToken);

	/// <summary>
	/// Reads the behaviour of the upstream services over the last days.
	/// </summary>
	/// <param name="days">The number of days to look back, from 1 to 90.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The report, or the failure.</returns>
	Task<Result<SourceHealthReportResponse>> GetSourceHealthAsync(int days, CancellationToken cancellationToken);

	/// <summary>
	/// Reads the region-wide daily totals of spot availability.
	/// </summary>
	/// <param name="days">The number of days to look back, from 1 to 30.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The totals, or the failure.</returns>
	Task<Result<AvailabilityTotalsResponse>> GetAvailabilityTotalsAsync(int days, CancellationToken cancellationToken);

	/// <summary>
	/// Changes the schedule of one refresh job of an area.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="job">The refresh job: Daily, Roadworks, CityDocuments, CitySectors or VehicleModels.</param>
	/// <param name="request">The new cron expression and enabled flag.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>Success, or the failure; <see cref="AdminApiErrors.ValidationCode"/> carries the API's sentence about the expression.</returns>
	Task<Result> ChangeScheduleAsync(string areaCode, string job, ChangeScheduleRequest request, CancellationToken cancellationToken);

	/// <summary>
	/// Asks for a refresh job of an area to run now.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="request">The request identifier, new for each click, and the job.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>Success when the API accepted the request, else the failure.</returns>
	Task<Result> RequestRefreshAsync(string areaCode, RequestRefreshRequest request, CancellationToken cancellationToken);
	#endregion
}
