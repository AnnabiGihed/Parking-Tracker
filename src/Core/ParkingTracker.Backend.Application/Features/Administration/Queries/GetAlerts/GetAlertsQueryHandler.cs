using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Backend.Application.Features.Administration.Services;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;
using ParkingTracker.Backend.Application.Resources;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetAlerts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetAlertsQuery"/>: collects the three kinds of open problem. A source is a problem when its
///              freshness is not Fresh now; a run is one when it failed within <see cref="RunWindow"/> and no later run of the same
///              area and job succeeded, listed once per area and job with its latest failure; a snapshot is one while it stays rejected,
///              because approving it publishes it and discarding
///              it deletes it. The alerts come ordered by kind, then area, so the list reads the same between calls.
/// </summary>
public sealed class GetAlertsQueryHandler : IQueryHandler<GetAlertsQuery, IReadOnlyList<AdminAlert>>
{
	#region Constants
	/// <summary>
	/// The most rejected snapshots the alerts list.
	/// </summary>
	private const int RejectedLimit = 200;
	#endregion

	#region Static Instances
	/// <summary>
	/// How far back a failed run still counts as an open problem: longer than the month between two runs of the monthly jobs, so that
	/// their failure stays listed until the next run (ADR-0052).
	/// </summary>
	public static readonly TimeSpan RunWindow = TimeSpan.FromDays(45);
	#endregion

	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// Reads the runs and the snapshots.
	/// </summary>
	private readonly IAdminReader reader;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetAlertsQueryHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="reader">Reads the runs and the snapshots.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetAlertsQueryHandler(ICoverageAreaRepository areas, IAdminReader reader, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.reader = reader;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<AdminAlert>>> Handle(GetAlertsQuery request, CancellationToken cancellationToken)
	{
		var now = clock.GetUtcNow();
		var alerts = new List<AdminAlert>();
		foreach (var area in await areas.ListAsync(cancellationToken).ConfigureAwait(false))
		{
			alerts.AddRange(FreshnessEntries.Of(area, now)
				.Where(entry => entry.Status != FreshnessStatus.Fresh)
				.Select(entry => new AdminAlert(
					AlertKind.SourceNotFresh,
					area.Code.Value,
					entry.Source,
					null,
					null,
					ResourceTextFormatter.Format(AlertTexts.SourceStatus, entry.Source, entry.Status),
					entry.VerifiedAtUtc)));
		}

		var failedRuns = await reader.ListFailedRunsWithoutLaterSuccessAsync(now.UtcDateTime - RunWindow, cancellationToken).ConfigureAwait(false);
		alerts.AddRange(failedRuns.DistinctBy(run => (run.AreaCode, run.Job)).Select(run => new AdminAlert(
			AlertKind.RunFailed,
			run.AreaCode,
			null,
			run.Job,
			run.Id,
			ResourceTextFormatter.Format(AlertTexts.RunFailed, run.Job, run.FailureCode ?? AlertTexts.UnknownFailure),
			run.FinishedAtUtc ?? run.StartedAtUtc)));

		var rejected = await reader.ListDatasetsAsync(new DatasetFilter(null, null, SnapshotStatus.Rejected), RejectedLimit, cancellationToken).ConfigureAwait(false);
		alerts.AddRange(rejected.Select(snapshot => new AdminAlert(
			AlertKind.SnapshotRejected,
			snapshot.AreaCode,
			snapshot.Source,
			null,
			snapshot.Id,
			ResourceTextFormatter.Format(AlertTexts.SnapshotRejected, snapshot.Source, snapshot.RowCount, snapshot.RejectionCode ?? AlertTexts.NoReasonRecorded),
			snapshot.FetchedAtUtc)));

		IReadOnlyList<AdminAlert> ordered = alerts
			.OrderBy(alert => alert.Kind)
			.ThenBy(alert => alert.AreaCode, StringComparer.Ordinal)
			.ThenBy(alert => alert.Source)
			.ToList();
		return Result.Success(ordered);
	}
	#endregion
}
