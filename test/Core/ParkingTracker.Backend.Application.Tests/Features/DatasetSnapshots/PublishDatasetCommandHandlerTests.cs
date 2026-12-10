using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Services;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.PublishDataset;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Backend.Application.Tests.Features.RefreshRuns;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PublishDatasetCommandHandler"/> with the ports replaced: a new dataset is published and the
///              previous snapshot superseded, an identical one is only verified, a dataset that drops too far is rejected but saved,
///              a failed download discards its rows, a busy area is recorded as a transient failure, and the commit happens only when
///              everything was saved.
/// </summary>
public sealed class PublishDatasetCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The publication transactions.
	/// </summary>
	private readonly IPublicationTransactions transactions = Substitute.For<IPublicationTransactions>();

	/// <summary>
	/// The open transaction.
	/// </summary>
	private readonly IPublicationTransaction transaction = Substitute.For<IPublicationTransaction>();

	/// <summary>
	/// The row stager.
	/// </summary>
	private readonly ISnapshotRowStager stager = Substitute.For<ISnapshotRowStager>();

	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas = Substitute.For<ICoverageAreaRepository>();

	/// <summary>
	/// The refresh runs.
	/// </summary>
	private readonly IRefreshRunRepository runs = Substitute.For<IRefreshRunRepository>();

	/// <summary>
	/// The snapshots.
	/// </summary>
	private readonly IDatasetSnapshotRepository snapshots = Substitute.For<IDatasetSnapshotRepository>();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 2, 4, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The area of the region.
	/// </summary>
	private readonly CoverageArea area = RefreshTestData.Region();

	/// <summary>
	/// The running run.
	/// </summary>
	private readonly RefreshRun run;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishDatasetCommandHandlerTests"/> class.
	/// </summary>
	public PublishDatasetCommandHandlerTests()
	{
		run = RefreshTestData.RunOf(RefreshJob.Daily, clock);
		_ = transactions.BeginAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success(transaction)));
		_ = areas.FindByCodeAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<CoverageArea?>(area));
		_ = runs.FindByIdAsync(run.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(run));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
	}
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that a new dataset is published, saved with its snapshot and committed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithANewDataset_ShouldPublishAndCommit()
	{
		var result = await Handler().Handle(Command(Download(SourceKind.CarParks, 10, 'a')), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Published);
		result.Value.Rows.Should().Be(10);
		area.Datasets.Should().ContainSingle(dataset => dataset.Source == SourceKind.CarParks && dataset.RowCount == 10);
		await snapshots.Received(1).AddAsync(Arg.Is<DatasetSnapshot>(snapshot => snapshot.Status == SnapshotStatus.Published), Arg.Any<CancellationToken>());
		await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
		await transaction.DidNotReceive().DiscardRowsAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a second dataset with other content supersedes the first snapshot.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAChangedDataset_ShouldSupersedeThePreviousSnapshot()
	{
		var previous = PublishedBefore(SourceKind.CarParks, 10, 'a');

		var result = await Handler().Handle(Command(Download(SourceKind.CarParks, 12, 'b')), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Published);
		previous.Status.Should().Be(SnapshotStatus.Superseded);
	}

	/// <summary>
	/// Verifies that identical content discards the copied rows, keeps the published snapshot and reports unchanged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithTheSameContent_ShouldDiscardTheRowsAndReportUnchanged()
	{
		_ = PublishedBefore(SourceKind.CarParks, 10, 'a');

		var result = await Handler().Handle(Command(Download(SourceKind.CarParks, 10, 'a')), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Unchanged);
		await transaction.Received(1).DiscardRowsAsync(Arg.Any<CancellationToken>());
		await snapshots.DidNotReceive().AddAsync(Arg.Any<DatasetSnapshot>(), Arg.Any<CancellationToken>());
		await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a dataset that drops beyond the guard is rejected, its snapshot saved, and the published one kept.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheDatasetDropsBeyondTheGuard_ShouldSaveARejectedSnapshotAndKeepThePublishedOne()
	{
		var previous = PublishedBefore(SourceKind.CarParks, 100, 'a');

		var result = await Handler().Handle(Command(Download(SourceKind.CarParks, 10, 'b')), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Rejected);
		result.Value.FailureCode.Should().Be(FailureCode.GuardRejected);
		previous.Status.Should().Be(SnapshotStatus.Published);
		await snapshots.Received(1).AddAsync(Arg.Is<DatasetSnapshot>(snapshot => snapshot.Status == SnapshotStatus.Rejected), Arg.Any<CancellationToken>());
		await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the works source tolerates a drop of forty-five percent that other sources refuse.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAWorksDropOfFortyFivePercent_ShouldPublish()
	{
		_ = PublishedBefore(SourceKind.Works, 100, 'a');

		var result = await Handler(RefreshJob.Roadworks).Handle(Command(Download(SourceKind.Works, 55, 'b')), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Published);
	}

	/// <summary>
	/// Verifies that an empty dataset is always refused, even for works.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithNoRows_ShouldReject()
	{
		_ = PublishedBefore(SourceKind.Works, 100, 'a');

		var result = await Handler(RefreshJob.Roadworks).Handle(Command(Download(SourceKind.Works, 0, 'b')), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Rejected);
	}

	/// <summary>
	/// Verifies that a failed download discards the rows, keeps the published dataset and records the failure on the area.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheDownloadFailed_ShouldDiscardTheRowsAndRecordTheFailure()
	{
		_ = PublishedBefore(SourceKind.CarParks, 10, 'a');
		var download = Download(SourceKind.CarParks, 0, 'c');
		_ = download.Failure.Returns(new Error("Mobility.Unavailable", "The source is down."));

		var result = await Handler().Handle(Command(download), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Failed);
		result.Value.FailureCode!.Value.Should().Be("Mobility.Unavailable");
		area.Datasets.Single().LastFailureCode!.Value.Should().Be("Mobility.Unavailable");
		await transaction.Received(1).DiscardRowsAsync(Arg.Any<CancellationToken>());
		await snapshots.DidNotReceive().AddAsync(Arg.Any<DatasetSnapshot>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a busy area is recorded as a failed step with the transient code, without copying rows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheAreaIsBusy_ShouldRecordTheBusyFailure()
	{
		_ = transactions.BeginAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure<IPublicationTransaction>(PublicationErrors.AreaBusy, ResultExceptionType.Conflict)));
		var download = Download(SourceKind.CarParks, 10, 'a');

		var result = await Handler().Handle(Command(download), CancellationToken.None);

		result.Value.Outcome.Should().Be(StepOutcome.Failed);
		result.Value.FailureCode!.Value.Should().Be(PublicationErrors.AreaBusyCode);
		await download.DidNotReceive().StageAsync(Arg.Any<ISnapshotRowStager>(), Arg.Any<DatasetSnapshotId>(), Arg.Any<CancellationToken>());
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that another failure to open the transaction is returned and nothing is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheTransactionCannotBegin_ShouldReturnTheFailure()
	{
		var failure = new Error("Test.NoTransaction", "No transaction.");
		_ = transactions.BeginAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure<IPublicationTransaction>(failure)));

		var result = await Handler().Handle(Command(Download(SourceKind.CarParks, 10, 'a')), CancellationToken.None);

		result.Error.Should().Be(failure);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a run that is not running is refused before anything is copied.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARunThatIsNotRunning_ShouldFailAsConflict()
	{
		_ = run.Abandon(clock);
		var download = Download(SourceKind.CarParks, 10, 'a');

		var result = await Handler().Handle(Command(download), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.RunNotRunning);
		await download.DidNotReceive().StageAsync(Arg.Any<ISnapshotRowStager>(), Arg.Any<DatasetSnapshotId>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed save is returned and the transaction is not committed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheSaveFails_ShouldNotCommit()
	{
		var failure = new Error("Test.SaveFailed", "The save failed.");
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(failure)));

		var result = await Handler().Handle(Command(Download(SourceKind.CarParks, 10, 'a')), CancellationToken.None);

		result.Error.Should().Be(failure);
		await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the handler under test and, for a job other than the daily one, makes the repository return a run of that job.
	/// </summary>
	/// <param name="job">The job of the run.</param>
	/// <returns>The handler.</returns>
	private PublishDatasetCommandHandler Handler(RefreshJob job = RefreshJob.Daily)
	{
		if (job != RefreshJob.Daily)
		{
			var other = RefreshTestData.RunOf(job, clock);
			_ = runs.FindByIdAsync(run.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(other));
		}

		return new PublishDatasetCommandHandler(transactions, stager, areas, runs, snapshots, unitOfWork, clock);
	}

	/// <summary>
	/// Builds the command for the run.
	/// </summary>
	/// <param name="download">The download.</param>
	/// <returns>The command.</returns>
	private PublishDatasetCommand Command(IDatasetDownload download) => new(run.Id.Value, AreaCode.RegionValue, download);

	/// <summary>
	/// Builds a download that stages the given rows.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="rows">The number of rows staged.</param>
	/// <param name="hash">The character of the content hash.</param>
	/// <returns>The download.</returns>
	private static IDatasetDownload Download(SourceKind source, int rows, char hash)
	{
		var download = Substitute.For<IDatasetDownload>();
		_ = download.Source.Returns(source);
		_ = download.Requests.Returns(1);
		_ = download.Bytes.Returns(1000L);
		_ = download.Failure.Returns((Error?)null);
		_ = download.StageAsync(Arg.Any<ISnapshotRowStager>(), Arg.Any<DatasetSnapshotId>(), Arg.Any<CancellationToken>())
			.Returns(Task.FromResult(new StagedRows(rows, RefreshTestData.Hash(hash))));
		return download;
	}

	/// <summary>
	/// Publishes a dataset on the area and makes the snapshots repository return its published snapshot.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="rows">The rows.</param>
	/// <param name="hash">The character of the content hash.</param>
	/// <returns>The published snapshot.</returns>
	private DatasetSnapshot PublishedBefore(SourceKind source, int rows, char hash)
	{
		var earlier = clock.GetUtcNow().AddDays(-1);
		var snapshot = DatasetSnapshot.Stage(AreaCode.Region, source, RefreshTestData.Hash(hash), rows, earlier).Value;
		_ = snapshot.MarkValidated();
		_ = snapshot.MarkPublished();
		_ = area.PublishDataset(source, snapshot.Id, rows, RefreshTestData.Hash(hash), PublicationGuards.For(source), earlier);
		_ = snapshots.FindByIdAsync(snapshot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<DatasetSnapshot?>(snapshot));
		return snapshot;
	}
	#endregion
}
