using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.FinishRefreshRun;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.RefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="FinishRefreshRunCommandHandler"/> with the ports replaced: a run whose required sources all
///              ended succeeds, a missing source fails the run with its code, step failures and rows are reported, and unknown runs
///              and areas are refused.
/// </summary>
public sealed class FinishRefreshRunCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas = Substitute.For<ICoverageAreaRepository>();

	/// <summary>
	/// The refresh runs.
	/// </summary>
	private readonly IRefreshRunRepository runs = Substitute.For<IRefreshRunRepository>();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 2, 4, 0, 0, TimeSpan.Zero));
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FinishRefreshRunCommandHandlerTests"/> class.
	/// </summary>
	public FinishRefreshRunCommandHandlerTests()
	{
		_ = areas.FindByCodeAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<CoverageArea?>(RefreshTestData.Region()));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
	}
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that a run with all three sources published succeeds and reports its rows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenEveryRequiredSourceEnded_ShouldSucceedAndReportTheRows()
	{
		var run = RunWith(Published(SourceKind.Rules, 3), Published(SourceKind.CarParks, 2), Published(SourceKind.Chargers, 4), Published(SourceKind.AreaOutlines, 19), Published(SourceKind.Mailles, 91));

		var result = await Handler().Handle(new FinishRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Value.Status.Should().Be(RunStatus.Succeeded);
		result.Value.FailureCode.Should().BeNull();
		result.Value.StepFailures.Should().BeEmpty();
		result.Value.Rows.Should().BeEquivalentTo(new Dictionary<SourceKind, int> { [SourceKind.Rules] = 3, [SourceKind.CarParks] = 2, [SourceKind.Chargers] = 4, [SourceKind.AreaOutlines] = 19, [SourceKind.Mailles] = 91 });
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a source that never ended fails the run with the missing-source code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenARequiredSourceIsMissing_ShouldFailTheRunWithTheMissingSourceCode()
	{
		var run = RunWith(Published(SourceKind.Rules, 3), Published(SourceKind.CarParks, 2));

		var result = await Handler().Handle(new FinishRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.FailureCode.Should().Be(FailureCode.SourceMissing);
	}

	/// <summary>
	/// Verifies that the failure of a step is reported with its code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenAStepFailed_ShouldReportItsFailureCode()
	{
		var failure = FailureCode.Create("Mobility.Unavailable").Value;
		var run = RunWith(
			Published(SourceKind.Rules, 3),
			Published(SourceKind.CarParks, 2),
			SourceFetchReport.Failed(SourceKind.Chargers, FetchVolume.None, failure, "The source is down."));

		var result = await Handler().Handle(new FinishRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Value.Status.Should().Be(RunStatus.Failed);
		result.Value.StepFailures.Should().Equal(failure);
	}

	/// <summary>
	/// Verifies that an unknown run is reported as not found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAnUnknownRun_ShouldFailAsNotFound()
	{
		_ = runs.FindByIdAsync(Arg.Any<RefreshRunId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(null));

		var result = await Handler().Handle(new FinishRefreshRunCommand(Guid.NewGuid()), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.RunNotFound);
		result.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
	}

	/// <summary>
	/// Verifies that a run whose area is gone is reported as not found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAnUnknownArea_ShouldFailAsNotFound()
	{
		var run = RunWith();
		_ = areas.FindByCodeAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<CoverageArea?>(null));

		var result = await Handler().Handle(new FinishRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.AreaNotFound);
	}

	/// <summary>
	/// Verifies that a run that already finished is refused and nothing is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAFinishedRun_ShouldFailAsConflictAndNotSave()
	{
		var run = RunWith();
		_ = run.Abandon(clock);

		var result = await Handler().Handle(new FinishRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed save is returned.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheSaveFails_ShouldReturnTheFailure()
	{
		var failure = new Error("Test.SaveFailed", "The save failed.");
		var run = RunWith();
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(failure)));

		var result = await Handler().Handle(new FinishRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Error.Should().Be(failure);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the handler under test.
	/// </summary>
	/// <returns>The handler.</returns>
	private FinishRefreshRunCommandHandler Handler() => new(areas, runs, unitOfWork, clock);

	/// <summary>
	/// Builds a published report of a source.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="rows">The rows published.</param>
	/// <returns>The report.</returns>
	private static SourceFetchReport Published(SourceKind source, int rows) => SourceFetchReport.Published(source, DatasetSnapshotId.New(), FetchVolume.Create(1, rows, 100).Value);

	/// <summary>
	/// Starts a daily run of the region, records the reports and makes the repository find it.
	/// </summary>
	/// <param name="reports">The reports to record.</param>
	/// <returns>The run.</returns>
	private RefreshRun RunWith(params SourceFetchReport[] reports)
	{
		var run = RefreshTestData.RunOf(RefreshJob.Daily, clock);
		foreach (var report in reports)
		{
			_ = run.RecordFetch(report, clock.GetUtcNow(), clock);
		}

		_ = runs.FindByIdAsync(run.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(run));
		return run;
	}
	#endregion
}
