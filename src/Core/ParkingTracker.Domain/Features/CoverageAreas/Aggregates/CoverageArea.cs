using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Domain.Primitives;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A municipality or the region whose upstream parking data the server keeps, with the schedule of each of its refresh
///              jobs and the dataset it publishes for each source. It alone decides whether a new snapshot is published: the
///              content hash tells an unchanged dataset apart, and the publication guard refuses an empty or shrunken one. A
///              dataset's verification moment only moves forward, and freshness is computed at every request, never stored.
///
///              Every behaviour takes the current moment, so the aggregate holds no clock. A refused publication still raises
///              <see cref="DatasetRejectedDomainEvent"/> and records the failure, so the caller saves the area after a failure too.
/// </summary>
public sealed class CoverageArea : AggregateRoot<CoverageAreaId>
{
	#region Constants
	/// <summary>
	/// The code of the City of Brussels, the only area with the City documents check.
	/// </summary>
	public const string CityOfBrusselsCode = "bruxelles";
	#endregion

	#region Static Instances
	/// <summary>
	/// The sources the daily job of a municipality refreshes.
	/// </summary>
	private static readonly SourceKind[] MunicipalityDailySources = [SourceKind.Zones, SourceKind.Spaces, SourceKind.AddressPoints];

	/// <summary>
	/// The sources the daily job of the region refreshes: the rules, the car parks, the chargers, the outlines of the municipalities
	/// and the mailles, whose codes cross the borders of the municipalities.
	/// </summary>
	private static readonly SourceKind[] RegionDailySources = [SourceKind.Rules, SourceKind.CarParks, SourceKind.Chargers, SourceKind.AreaOutlines, SourceKind.Mailles];

	/// <summary>
	/// The reference data the region publishes outside any refresh job: seeded once, then changed by a reviewed seed version
	/// (ADR-0043). No run requires them, so a run never waits for them and the freshness reports skip them. The City sectors are not
	/// here: <see cref="RefreshJob.CitySectors"/> rebuilds them, and neither are the car models, which
	/// <see cref="RefreshJob.VehicleModels"/> rebuilds. The vehicle makes and the low-emission zone rules are published again at every
	/// start of the jobs host, so a reviewed change of their seed files reaches the server without a refresh job (ADR-0048).
	/// </summary>
	private static readonly SourceKind[] RegionReferenceSources = [SourceKind.Municipalities, SourceKind.ToleranceSectors, SourceKind.VehicleMakes, SourceKind.LowEmissionZoneRules];
	#endregion

	#region Fields
	/// <summary>
	/// The published dataset of each source, at most one per source.
	/// </summary>
	private readonly List<PublishedDataset> datasets = [];

	/// <summary>
	/// The schedule of each refresh job that has one.
	/// </summary>
	private readonly Dictionary<RefreshJob, RefreshSchedule> schedules = [];
	#endregion

	#region Properties
	/// <summary>
	/// Gets the code of the area.
	/// </summary>
	public AreaCode Code { get; private set; } = default!;

	/// <summary>
	/// Gets what the area covers, which decides its jobs and sources.
	/// </summary>
	public AreaKind Kind { get; private set; }

	/// <summary>
	/// Gets the published dataset of each source published so far.
	/// </summary>
	public IReadOnlyCollection<PublishedDataset> Datasets => datasets.AsReadOnly();

	/// <summary>
	/// Gets the schedule of each refresh job that has one.
	/// </summary>
	public IReadOnlyDictionary<RefreshJob, RefreshSchedule> Schedules => schedules.AsReadOnly();

	/// <summary>
	/// Gets the refresh jobs of the area: daily for every area, roadworks, the City sectors and the vehicle models for the region, the City documents for Bruxelles.
	/// </summary>
	public IReadOnlyList<RefreshJob> Jobs => Kind switch
	{
		AreaKind.Region => [RefreshJob.Daily, RefreshJob.Roadworks, RefreshJob.CitySectors, RefreshJob.VehicleModels],
		_ when string.Equals(Code.Value, CityOfBrusselsCode, StringComparison.Ordinal) => [RefreshJob.Daily, RefreshJob.CityDocuments],
		_ => [RefreshJob.Daily],
	};
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CoverageArea"/> class for the persistence layer.
	/// </summary>
	private CoverageArea()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="CoverageArea"/> class.
	/// </summary>
	/// <param name="code">The code of the area.</param>
	/// <param name="kind">What the area covers.</param>
	private CoverageArea(AreaCode code, AreaKind kind)
		: base(CoverageAreaId.New())
	{
		Code = code;
		Kind = kind;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates an area without schedules or datasets.
	/// </summary>
	/// <param name="code">The code of the area.</param>
	/// <param name="kind">What the area covers.</param>
	/// <returns>The area, or a <see cref="CoverageAreaErrors.AreaCodeDoesNotMatchKind"/> failure when only one of the code and the
	/// kind says region.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
	public static Result<CoverageArea> Create(AreaCode code, AreaKind kind)
	{
		ArgumentNullException.ThrowIfNull(code);
		if (code.IsRegion != (kind == AreaKind.Region))
		{
			return Result.Failure<CoverageArea>(CoverageAreaErrors.AreaCodeDoesNotMatchKind);
		}

		return new CoverageArea(code, kind);
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Lists the sources a refresh job of the area must publish or verify for its run to succeed.
	/// </summary>
	/// <param name="job">The refresh job.</param>
	/// <returns>The required sources, or a <see cref="CoverageAreaErrors.JobNotServed"/> failure when the area has no such job.</returns>
	public Result<IReadOnlyList<SourceKind>> RequiredSourcesOf(RefreshJob job)
	{
		if (!Jobs.Contains(job))
		{
			return Result.Failure<IReadOnlyList<SourceKind>>(CoverageAreaErrors.JobNotServed(job, Code));
		}

		return Result.Success(SourcesOfJob(job));
	}

	/// <summary>
	/// Sets the schedule of a refresh job; setting the schedule it already has changes nothing and raises no event.
	/// </summary>
	/// <param name="job">The refresh job.</param>
	/// <param name="schedule">The new schedule.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>Success, or a <see cref="CoverageAreaErrors.JobNotServed"/> failure.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="schedule"/> is <see langword="null"/>.</exception>
	public Result ChangeSchedule(RefreshJob job, RefreshSchedule schedule, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(schedule);
		if (!Jobs.Contains(job))
		{
			return Result.Failure(CoverageAreaErrors.JobNotServed(job, Code));
		}

		if (schedules.TryGetValue(job, out var current) && current == schedule)
		{
			return Result.Success();
		}

		schedules[job] = schedule;
		RaiseDomainEvent(new CoverageAreaScheduleChangedDomainEvent(
			Guid.NewGuid(), now.UtcDateTime, Id.Value, Code.Value, job.ToString(), schedule.CronExpression, schedule.Enabled));
		return Result.Success();
	}

	/// <summary>
	/// Asks for a refresh job of the area to run now, whatever its schedule.
	/// </summary>
	/// <param name="job">The refresh job.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>Success, or a <see cref="CoverageAreaErrors.JobNotServed"/> failure.</returns>
	public Result RequestRefresh(RefreshJob job, DateTimeOffset now)
	{
		if (!Jobs.Contains(job))
		{
			return Result.Failure(CoverageAreaErrors.JobNotServed(job, Code));
		}

		RaiseDomainEvent(new RefreshRequestedDomainEvent(Guid.NewGuid(), now.UtcDateTime, Id.Value, Code.Value, job.ToString()));
		return Result.Success();
	}

	/// <summary>
	/// Offers a validated snapshot as the dataset of a source. The same content only moves the verification moment forward; new
	/// content is published when the guard accepts it against the published row count, and refused otherwise.
	/// </summary>
	/// <param name="source">The source of the snapshot.</param>
	/// <param name="snapshotId">The identifier of the snapshot.</param>
	/// <param name="rowCount">The number of rows of the snapshot.</param>
	/// <param name="contentHash">The hash of the rows of the snapshot.</param>
	/// <param name="guard">The publication guard of the source.</param>
	/// <param name="verifiedAt">When the content was fetched and checked.</param>
	/// <returns>
	/// <see cref="PublicationOutcome.Published"/> or <see cref="PublicationOutcome.VerifiedUnchanged"/>; a
	/// <see cref="CoverageAreaErrors.SourceNotServed"/> or <see cref="CoverageAreaErrors.RowCountInvalid"/> validation failure; a
	/// <see cref="CoverageAreaErrors.VerificationMovedBack"/> conflict; or the guard's failure with the
	/// <see cref="FailureCode.GuardRejected"/> code, after which the rejection event and the failure are on the area to save.
	/// </returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public Result<PublicationOutcome> PublishDataset(SourceKind source, DatasetSnapshotId snapshotId, int rowCount, ContentHash contentHash, PublicationGuard guard, DateTimeOffset verifiedAt)
	{
		ArgumentNullException.ThrowIfNull(guard);
		var checkedOffer = CheckOffer(source, snapshotId, rowCount, contentHash, verifiedAt);
		if (checkedOffer.IsFailure)
		{
			return Result.Failure<PublicationOutcome>(checkedOffer.Error, checkedOffer.ResultExceptionType);
		}

		var current = FindDataset(source);
		var verifiedAtUtc = verifiedAt.UtcDateTime;
		if (current is not null && current.ContentHash == contentHash)
		{
			current.MarkVerified(verifiedAtUtc);
			RaiseDomainEvent(new DatasetVerifiedUnchangedDomainEvent(Guid.NewGuid(), verifiedAtUtc, Id.Value, source.ToString(), current.SnapshotId.Value, verifiedAtUtc));
			return PublicationOutcome.VerifiedUnchanged;
		}

		var guarded = guard.Check(current?.RowCount, rowCount);
		if (guarded.IsFailure)
		{
			current?.RecordFailure(FailureCode.GuardRejected, verifiedAtUtc);
			RaiseDomainEvent(new DatasetRejectedDomainEvent(Guid.NewGuid(), verifiedAtUtc, Id.Value, source.ToString(), snapshotId.Value, FailureCode.GuardRejectedValue));
			return Result.Failure<PublicationOutcome>(guarded.Error);
		}

		Publish(current, source, snapshotId, rowCount, contentHash, verifiedAtUtc);
		return PublicationOutcome.Published;
	}

	/// <summary>
	/// Publishes a snapshot the guard refused, because an admin approved it; the guard is not asked again.
	/// </summary>
	/// <param name="source">The source of the snapshot.</param>
	/// <param name="snapshotId">The identifier of the snapshot.</param>
	/// <param name="rowCount">The number of rows of the snapshot.</param>
	/// <param name="contentHash">The hash of the rows of the snapshot.</param>
	/// <param name="approvedAt">When the admin approved it; the content counts as verified then.</param>
	/// <returns>Success; a <see cref="CoverageAreaErrors.SourceNotServed"/> or <see cref="CoverageAreaErrors.RowCountInvalid"/>
	/// validation failure; or a <see cref="CoverageAreaErrors.VerificationMovedBack"/> conflict.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public Result PublishApprovedDataset(SourceKind source, DatasetSnapshotId snapshotId, int rowCount, ContentHash contentHash, DateTimeOffset approvedAt)
	{
		var checkedOffer = CheckOffer(source, snapshotId, rowCount, contentHash, approvedAt);
		if (checkedOffer.IsFailure)
		{
			return checkedOffer;
		}

		Publish(FindDataset(source), source, snapshotId, rowCount, contentHash, approvedAt.UtcDateTime);
		return Result.Success();
	}

	/// <summary>
	/// Records that a refresh of a source failed, which turns a stale dataset into a failing one. A source never published has no
	/// dataset to mark and stays missing.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="failureCode">Why the refresh failed.</param>
	/// <param name="failedAt">When it failed.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failureCode"/> is <see langword="null"/>.</exception>
	public void RecordRefreshFailure(SourceKind source, FailureCode failureCode, DateTimeOffset failedAt)
	{
		ArgumentNullException.ThrowIfNull(failureCode);
		var current = FindDataset(source);
		if (current is null)
		{
			return;
		}

		current.RecordFailure(failureCode, failedAt.UtcDateTime);
		Version++;
	}

	/// <summary>
	/// Evaluates the published dataset of a source against its maximum age, measured from its last verification.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="now">The current moment.</param>
	/// <param name="policy">The maximum age of each source.</param>
	/// <returns>Fresh, stale, failing, or missing when the source was never published.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="policy"/> is <see langword="null"/>.</exception>
	public Freshness GetFreshness(SourceKind source, DateTimeOffset now, FreshnessPolicy policy)
	{
		ArgumentNullException.ThrowIfNull(policy);
		return FindDataset(source)?.EvaluateAt(now.UtcDateTime, policy.MaximumAgeOf(source)) ?? Freshness.Missing;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Checks what every offered snapshot must satisfy: a source of the area, a row count of zero or more, and a verification
	/// moment no earlier than the published one.
	/// </summary>
	/// <param name="source">The source of the snapshot.</param>
	/// <param name="snapshotId">The identifier of the snapshot.</param>
	/// <param name="rowCount">The number of rows.</param>
	/// <param name="contentHash">The hash of the rows.</param>
	/// <param name="verifiedAt">When the content was verified.</param>
	/// <returns>Success, or the first failure.</returns>
	private Result CheckOffer(SourceKind source, DatasetSnapshotId snapshotId, int rowCount, ContentHash contentHash, DateTimeOffset verifiedAt)
	{
		ArgumentNullException.ThrowIfNull(snapshotId);
		ArgumentNullException.ThrowIfNull(contentHash);
		if (!IsServed(source))
		{
			return Result.Failure(CoverageAreaErrors.SourceNotServed(source, Kind));
		}

		if (rowCount < 0)
		{
			return Result.Failure(CoverageAreaErrors.RowCountInvalid);
		}

		var current = FindDataset(source);
		if (current is not null && verifiedAt.UtcDateTime < current.VerifiedAtUtc)
		{
			return Result.Failure(CoverageAreaErrors.VerificationMovedBack, ResultExceptionType.Conflict);
		}

		return Result.Success();
	}

	/// <summary>
	/// Makes a snapshot the published dataset of its source and raises the publication events: always
	/// <see cref="DatasetPublishedDomainEvent"/>, and <see cref="OfficialListChangedDomainEvent"/> when the City documents changed.
	/// </summary>
	/// <param name="current">The dataset published so far, or <see langword="null"/> for a first publication.</param>
	/// <param name="source">The source.</param>
	/// <param name="snapshotId">The identifier of the snapshot.</param>
	/// <param name="rowCount">The number of rows.</param>
	/// <param name="contentHash">The hash of the rows.</param>
	/// <param name="verifiedAtUtc">When the content was verified, in UTC.</param>
	private void Publish(PublishedDataset? current, SourceKind source, DatasetSnapshotId snapshotId, int rowCount, ContentHash contentHash, DateTime verifiedAtUtc)
	{
		var superseded = current?.SnapshotId;
		if (current is null)
		{
			datasets.Add(PublishedDataset.Publish(source, snapshotId, rowCount, contentHash, verifiedAtUtc));
		}
		else
		{
			current.Replace(snapshotId, rowCount, contentHash, verifiedAtUtc);
		}

		RaiseDomainEvent(new DatasetPublishedDomainEvent(Guid.NewGuid(), verifiedAtUtc, Id.Value, source.ToString(), snapshotId.Value, rowCount, superseded?.Value));
		if (source == SourceKind.CityDocuments && superseded is not null)
		{
			RaiseDomainEvent(new OfficialListChangedDomainEvent(Guid.NewGuid(), verifiedAtUtc, Id.Value, Code.Value, snapshotId.Value));
		}
	}

	/// <summary>
	/// Lists the sources a refresh job refreshes for an area of this kind, without checking that the area runs the job.
	/// </summary>
	/// <param name="job">The refresh job.</param>
	/// <returns>The sources of the job.</returns>
	private IReadOnlyList<SourceKind> SourcesOfJob(RefreshJob job)
	{
		return job switch
		{
			RefreshJob.Roadworks => [SourceKind.Works],
			RefreshJob.CityDocuments => [SourceKind.CityDocuments],
			RefreshJob.CitySectors => [SourceKind.CitySectors],
			RefreshJob.VehicleModels => [SourceKind.VehicleModels],
			_ => Kind == AreaKind.Region ? RegionDailySources : MunicipalityDailySources,
		};
	}

	/// <summary>
	/// Determines whether the area publishes a source: through one of its jobs, or, for the region, as reference data.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns><see langword="true"/> when the area may be offered a dataset of the source.</returns>
	private bool IsServed(SourceKind source)
	{
		return Jobs.SelectMany(SourcesOfJob).Contains(source) || (Kind == AreaKind.Region && RegionReferenceSources.Contains(source));
	}

	/// <summary>
	/// Finds the published dataset of a source.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The dataset, or <see langword="null"/> when the source was never published.</returns>
	private PublishedDataset? FindDataset(SourceKind source)
	{
		return datasets.Find(dataset => dataset.Source == source);
	}
	#endregion
}
