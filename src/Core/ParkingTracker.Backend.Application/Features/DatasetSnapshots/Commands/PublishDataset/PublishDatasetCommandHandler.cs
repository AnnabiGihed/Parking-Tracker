using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Services;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.PublishDataset;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="PublishDatasetCommand"/> (architecture 5.6). Everything happens in one publication transaction that
///              holds the lock of the area: the download streams its rows into a new snapshot, the area decides (published,
///              unchanged or refused by the guard of the source), and the snapshot, the area, the step of the run and the outbox
///              events are saved and committed together, so nothing is half visible. A failed download and an unchanged dataset
///              leave no rows; a dataset the guard refuses keeps its rejected snapshot with its rows for the admin to approve, and the
///              area, which holds the recorded failure, is saved too. When the area stays locked, the step fails with a transient code.
/// </summary>
public sealed class PublishDatasetCommandHandler : ICommandHandler<PublishDatasetCommand, PublishedStep>
{
	#region Fields
	/// <summary>
	/// Opens the publication transaction.
	/// </summary>
	private readonly IPublicationTransactions transactions;

	/// <summary>
	/// Writes the rows of the snapshot.
	/// </summary>
	private readonly ISnapshotRowStager stager;

	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// The refresh runs.
	/// </summary>
	private readonly IRefreshRunRepository runs;

	/// <summary>
	/// The dataset snapshots.
	/// </summary>
	private readonly IDatasetSnapshotRepository snapshots;

	/// <summary>
	/// Saves the aggregates.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishDatasetCommandHandler"/> class.
	/// </summary>
	/// <param name="transactions">Opens the publication transaction.</param>
	/// <param name="stager">Writes the rows of the snapshot.</param>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="runs">The refresh runs.</param>
	/// <param name="snapshots">The dataset snapshots.</param>
	/// <param name="unitOfWork">Saves the aggregates.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public PublishDatasetCommandHandler(
		IPublicationTransactions transactions,
		ISnapshotRowStager stager,
		ICoverageAreaRepository areas,
		IRefreshRunRepository runs,
		IDatasetSnapshotRepository snapshots,
		IUnitOfWork unitOfWork,
		TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(transactions);
		ArgumentNullException.ThrowIfNull(stager);
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(runs);
		ArgumentNullException.ThrowIfNull(snapshots);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.transactions = transactions;
		this.stager = stager;
		this.areas = areas;
		this.runs = runs;
		this.snapshots = snapshots;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<PublishedStep>> Handle(PublishDatasetCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var code = AreaCode.Create(request.AreaCode);
		if (code.IsFailure)
		{
			return Result.Failure<PublishedStep>(code.Error, code.ResultExceptionType);
		}

		var fetchStartedAt = clock.GetUtcNow();
		var begun = await transactions.BeginAsync(code.Value, cancellationToken).ConfigureAwait(false);
		if (begun.IsFailure)
		{
			return string.Equals(begun.Error.Code, PublicationErrors.AreaBusyCode, StringComparison.Ordinal)
				? await RecordAreaBusyAsync(request, code.Value, fetchStartedAt, cancellationToken).ConfigureAwait(false)
				: Result.Failure<PublishedStep>(begun.Error, begun.ResultExceptionType);
		}

		var transaction = begun.Value;
		await using (transaction.ConfigureAwait(false))
		{
			return await PublishAsync(request, code.Value, fetchStartedAt, transaction, cancellationToken).ConfigureAwait(false);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Downloads, decides, records the step and commits, inside the open transaction.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <param name="code">The code of the area.</param>
	/// <param name="fetchStartedAt">When the fetch started.</param>
	/// <param name="transaction">The open publication transaction.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>What happened to the source, or the failure; the transaction is rolled back on a failure.</returns>
	private async Task<Result<PublishedStep>> PublishAsync(
		PublishDatasetCommand request,
		AreaCode code,
		DateTimeOffset fetchStartedAt,
		IPublicationTransaction transaction,
		CancellationToken cancellationToken)
	{
		var loaded = await LoadAsync(request.RunId, code, cancellationToken).ConfigureAwait(false);
		if (loaded.IsFailure)
		{
			return Result.Failure<PublishedStep>(loaded.Error, loaded.ResultExceptionType);
		}

		var (run, area) = loaded.Value;
		var download = request.Download;
		var snapshotId = DatasetSnapshotId.New();
		var staged = await download.StageAsync(stager, snapshotId, cancellationToken).ConfigureAwait(false);
		var volume = FetchVolume.Create(download.Requests, staged.RowCount, download.Bytes);
		if (volume.IsFailure)
		{
			return Result.Failure<PublishedStep>(volume.Error, volume.ResultExceptionType);
		}

		var decided = download.Failure is { } failure
			? await FailAsync(area, download.Source, failure, volume.Value, transaction, cancellationToken).ConfigureAwait(false)
			: await OfferAsync(area, download.Source, snapshotId, staged, volume.Value, fetchStartedAt, transaction, cancellationToken).ConfigureAwait(false);
		if (decided.IsFailure)
		{
			return Result.Failure<PublishedStep>(decided.Error, decided.ResultExceptionType);
		}

		var recorded = run?.RecordFetch(decided.Value, fetchStartedAt, clock) ?? Result.Success();
		if (recorded.IsFailure)
		{
			return Result.Failure<PublishedStep>(recorded.Error, recorded.ResultExceptionType);
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		if (save.IsFailure)
		{
			return Result.Failure<PublishedStep>(save.Error, save.ResultExceptionType);
		}

		await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
		return new PublishedStep(decided.Value.Outcome, decided.Value.FailureCode, staged.RowCount);
	}

	/// <summary>
	/// Records the step of a source whose publication could not lock the area, without a transaction.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <param name="code">The code of the area.</param>
	/// <param name="fetchStartedAt">When the fetch started.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>The failed step, or the failure.</returns>
	private async Task<Result<PublishedStep>> RecordAreaBusyAsync(PublishDatasetCommand request, AreaCode code, DateTimeOffset fetchStartedAt, CancellationToken cancellationToken)
	{
		if (request.RunId is null)
		{
			return Result.Failure<PublishedStep>(PublicationErrors.AreaBusy, ResultExceptionType.Conflict);
		}

		var loaded = await LoadAsync(request.RunId, code, cancellationToken).ConfigureAwait(false);
		if (loaded.IsFailure)
		{
			return Result.Failure<PublishedStep>(loaded.Error, loaded.ResultExceptionType);
		}

		var busy = FailureCode.Create(PublicationErrors.AreaBusyCode).Value;
		var report = SourceFetchReport.Failed(request.Download.Source, FetchVolume.None, busy, PublicationErrors.AreaBusy.Message);
		var recorded = loaded.Value.Run!.RecordFetch(report, fetchStartedAt, clock); // the run is present: a seed returned above
		if (recorded.IsFailure)
		{
			return Result.Failure<PublishedStep>(recorded.Error, recorded.ResultExceptionType);
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure
			? Result.Failure<PublishedStep>(save.Error, save.ResultExceptionType)
			: new PublishedStep(StepOutcome.Failed, busy, 0);
	}

	/// <summary>
	/// Loads the running run, when the publication has one, and the area, after the lock on the area, so both are current.
	/// </summary>
	/// <param name="runId">The identifier of the run, or <see langword="null"/> for a seed.</param>
	/// <param name="code">The code of the area.</param>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>The run (<see langword="null"/> for a seed) and the area, or the failure.</returns>
	private async Task<Result<(RefreshRun? Run, CoverageArea Area)>> LoadAsync(Guid? runId, AreaCode code, CancellationToken cancellationToken)
	{
		RefreshRun? run = null;
		if (runId is { } id)
		{
			run = await runs.FindByIdAsync(new RefreshRunId(id), cancellationToken).ConfigureAwait(false);
			if (run is null)
			{
				return Result.Failure<(RefreshRun?, CoverageArea)>(PublicationErrors.RunNotFound, ResultExceptionType.NotFound);
			}

			if (run.Status != RunStatus.Running)
			{
				return Result.Failure<(RefreshRun?, CoverageArea)>(PublicationErrors.RunNotRunning, ResultExceptionType.Conflict);
			}
		}

		var area = await areas.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
		return area is null
			? Result.Failure<(RefreshRun?, CoverageArea)>(PublicationErrors.AreaNotFound, ResultExceptionType.NotFound)
			: Result.Success((run, area));
	}

	/// <summary>
	/// Handles a download that stopped early: the rows are discarded and the area records the failure.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <param name="source">The source.</param>
	/// <param name="failure">Why the download stopped.</param>
	/// <param name="volume">How much the download moved.</param>
	/// <param name="transaction">The open publication transaction.</param>
	/// <param name="cancellationToken">Cancels the rollback.</param>
	/// <returns>The report of the failed step.</returns>
	private async Task<Result<SourceFetchReport>> FailAsync(
		CoverageArea area,
		SourceKind source,
		Error failure,
		FetchVolume volume,
		IPublicationTransaction transaction,
		CancellationToken cancellationToken)
	{
		await transaction.DiscardRowsAsync(cancellationToken).ConfigureAwait(false);
		var parsed = FailureCode.Create(failure.Code);
		var code = parsed.IsSuccess ? parsed.Value : FailureCode.Create("Refresh.Unexpected").Value;
		area.RecordRefreshFailure(source, code, clock.GetUtcNow());
		return SourceFetchReport.Failed(source, volume, code, failure.Message);
	}

	/// <summary>
	/// Offers the downloaded rows to the area and shapes the snapshot after its decision.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <param name="source">The source.</param>
	/// <param name="snapshotId">The identifier the rows were written under.</param>
	/// <param name="staged">The rows written and their hash.</param>
	/// <param name="volume">How much the download moved.</param>
	/// <param name="fetchStartedAt">When the fetch started, which is the fetch moment of the snapshot.</param>
	/// <param name="transaction">The open publication transaction.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>The report of the step, or the failure of a source or a verification that no run can fix.</returns>
	private async Task<Result<SourceFetchReport>> OfferAsync(
		CoverageArea area,
		SourceKind source,
		DatasetSnapshotId snapshotId,
		StagedRows staged,
		FetchVolume volume,
		DateTimeOffset fetchStartedAt,
		IPublicationTransaction transaction,
		CancellationToken cancellationToken)
	{
		var now = clock.GetUtcNow();
		var current = area.Datasets.FirstOrDefault(dataset => dataset.Source == source);
		var guard = PublicationGuards.For(source);

		// Read before the area replaces the published snapshot, which updates the dataset in place.
		var previousSnapshotId = current?.SnapshotId;
		if (current is not null && current.ContentHash.Equals(staged.ContentHash))
		{
			await transaction.DiscardRowsAsync(cancellationToken).ConfigureAwait(false);
			var verified = area.PublishDataset(source, current.SnapshotId, staged.RowCount, staged.ContentHash, guard, now);
			return verified.IsFailure
				? Result.Failure<SourceFetchReport>(verified.Error, verified.ResultExceptionType)
				: SourceFetchReport.Unchanged(source, current.SnapshotId, volume);
		}

		var staging = DatasetSnapshot.Stage(snapshotId, area.Code, source, staged.ContentHash, staged.RowCount, fetchStartedAt);
		if (staging.IsFailure)
		{
			await transaction.DiscardRowsAsync(cancellationToken).ConfigureAwait(false);
			return Result.Failure<SourceFetchReport>(staging.Error, staging.ResultExceptionType);
		}

		var snapshot = staging.Value;
		var published = area.PublishDataset(source, snapshot.Id, staged.RowCount, staged.ContentHash, guard, now);
		if (published.IsSuccess)
		{
			return await AcceptAsync(snapshot, previousSnapshotId, source, volume, cancellationToken).ConfigureAwait(false);
		}

		if (string.Equals(published.Error.Code, FailureCode.GuardRejectedValue, StringComparison.Ordinal))
		{
			return await RejectAsync(snapshot, source, volume, published.Error, cancellationToken).ConfigureAwait(false);
		}

		await transaction.DiscardRowsAsync(cancellationToken).ConfigureAwait(false);
		return Result.Failure<SourceFetchReport>(published.Error, published.ResultExceptionType);
	}

	/// <summary>
	/// Stores a published snapshot and supersedes the one it replaced.
	/// </summary>
	/// <param name="snapshot">The new snapshot.</param>
	/// <param name="previousId">The identifier of the snapshot that was published before, or <see langword="null"/>.</param>
	/// <param name="source">The source.</param>
	/// <param name="volume">How much the download moved.</param>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>The report of the published step, or the failure.</returns>
	private async Task<Result<SourceFetchReport>> AcceptAsync(DatasetSnapshot snapshot, DatasetSnapshotId? previousId, SourceKind source, FetchVolume volume, CancellationToken cancellationToken)
	{
		var moved = snapshot.MarkValidated();
		if (moved.IsSuccess)
		{
			moved = snapshot.MarkPublished();
		}

		if (moved.IsFailure)
		{
			return Result.Failure<SourceFetchReport>(moved.Error, moved.ResultExceptionType);
		}

		await snapshots.AddAsync(snapshot, cancellationToken).ConfigureAwait(false);
		if (previousId is not null)
		{
			var previous = await snapshots.FindByIdAsync(previousId, cancellationToken).ConfigureAwait(false);
			if (previous is { Status: SnapshotStatus.Published })
			{
				_ = previous.MarkSuperseded();
			}
		}

		return SourceFetchReport.Published(source, snapshot.Id, volume);
	}

	/// <summary>
	/// Keeps a snapshot the guard refused, rows included, for the admin to approve.
	/// </summary>
	/// <param name="snapshot">The refused snapshot.</param>
	/// <param name="source">The source.</param>
	/// <param name="volume">How much the download moved.</param>
	/// <param name="reason">Why the guard refused it.</param>
	/// <param name="cancellationToken">Cancels the staging.</param>
	/// <returns>The report of the rejected step, or the failure.</returns>
	private async Task<Result<SourceFetchReport>> RejectAsync(DatasetSnapshot snapshot, SourceKind source, FetchVolume volume, Error reason, CancellationToken cancellationToken)
	{
		var moved = snapshot.MarkValidated();
		if (moved.IsSuccess)
		{
			moved = snapshot.Reject(FailureCode.GuardRejected);
		}

		if (moved.IsFailure)
		{
			return Result.Failure<SourceFetchReport>(moved.Error, moved.ResultExceptionType);
		}

		await snapshots.AddAsync(snapshot, cancellationToken).ConfigureAwait(false);
		return SourceFetchReport.Rejected(source, snapshot.Id, volume, FailureCode.GuardRejected, reason.Message);
	}
	#endregion
}
