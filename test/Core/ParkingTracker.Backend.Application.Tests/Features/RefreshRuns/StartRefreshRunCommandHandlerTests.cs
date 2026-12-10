using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.RefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="StartRefreshRunCommandHandler"/> with the ports replaced: a first run, a retry of the latest
///              run, and the refusals (unknown area, job not served, already running, run of another job, superseded run).
/// </summary>
public sealed class StartRefreshRunCommandHandlerTests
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
	/// Initializes a new instance of the <see cref="StartRefreshRunCommandHandlerTests"/> class.
	/// </summary>
	public StartRefreshRunCommandHandlerTests()
	{
		_ = areas.FindByCodeAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<CoverageArea?>(RefreshTestData.Region()));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
		_ = runs.ListRunningAsync(Arg.Any<AreaCode>(), Arg.Any<RefreshJob>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RefreshRun>>([]));
	}
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that a first run is added, saved once, and returns the run with its required sources.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAFirstRun_ShouldAddAndSaveIt()
	{
		var result = await Handler().Handle(Command(RefreshJob.Daily, null), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Attempt.Should().Be(1);
		result.Value.RequiredSources.Should().BeEquivalentTo([SourceKind.Rules, SourceKind.CarParks, SourceKind.Chargers, SourceKind.AreaOutlines, SourceKind.Mailles]);
		await runs.Received(1).AddAsync(Arg.Is<RefreshRun>(run => run.Job == RefreshJob.Daily && run.Id.Value == result.Value.RunId), Arg.Any<CancellationToken>());
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an unknown area is reported as not found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAnUnknownArea_ShouldFailAsNotFound()
	{
		_ = areas.FindByCodeAsync(Arg.Any<AreaCode>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<CoverageArea?>(null));

		var result = await Handler().Handle(Command(RefreshJob.Daily, null), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.AreaNotFound);
		result.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
	}

	/// <summary>
	/// Verifies that a job the area does not serve is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAJobTheAreaDoesNotServe_ShouldFail()
	{
		var result = await Handler().Handle(Command(RefreshJob.CityDocuments, null), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		await runs.DidNotReceive().AddAsync(Arg.Any<RefreshRun>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a second run of a job that is still running is refused as a conflict.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheJobIsAlreadyRunning_ShouldFailAsConflict()
	{
		var running = RefreshTestData.RunOf(RefreshJob.Daily, clock);
		clock.Advance(TimeSpan.FromMinutes(30));
		GivenRunning(running);

		var result = await Handler().Handle(Command(RefreshJob.Daily, null), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.AlreadyRunning);
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
	}

	/// <summary>
	/// Verifies that a run that has been running for more than the stuck age is abandoned by the next start of its job, which then starts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheRunningRunIsStuck_ShouldAbandonItAndStart()
	{
		var stuck = RefreshTestData.RunOf(RefreshJob.Daily, clock);
		clock.Advance(StartRefreshRunCommandHandler.DefaultStuckAfter + TimeSpan.FromMinutes(1));
		GivenRunning(stuck);

		var result = await Handler().Handle(Command(RefreshJob.Daily, null), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		stuck.Status.Should().Be(RunStatus.Abandoned);
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the stuck age of the command replaces the default.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAShorterStuckAge_ShouldAbandonARunOlderThanIt()
	{
		var stuck = RefreshTestData.RunOf(RefreshJob.Daily, clock);
		clock.Advance(TimeSpan.FromMinutes(20));
		GivenRunning(stuck);
		var command = Command(RefreshJob.Daily, null) with { StuckAfter = TimeSpan.FromMinutes(10) };

		var result = await Handler().Handle(command, CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		stuck.Status.Should().Be(RunStatus.Abandoned);
	}

	/// <summary>
	/// Verifies that a retry of the latest failed run starts the next attempt.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARetryOfTheLatestRun_ShouldStartTheNextAttempt()
	{
		var previous = FailedRun(RefreshJob.Daily);
		GivenLatest(previous, previous);

		var result = await Handler().Handle(Command(RefreshJob.Daily, previous.Id.Value), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Attempt.Should().Be(2);
	}

	/// <summary>
	/// Verifies that a retry of a run that is not the latest of its job is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARetryOfASupersededRun_ShouldFailAsConflict()
	{
		var previous = FailedRun(RefreshJob.Daily);
		GivenLatest(previous, RefreshTestData.RunOf(RefreshJob.Daily, clock));

		var result = await Handler().Handle(Command(RefreshJob.Daily, previous.Id.Value), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.RetrySuperseded);
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
	}

	/// <summary>
	/// Verifies that a retry of a run of another job is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARetryOfARunOfAnotherJob_ShouldFailAsConflict()
	{
		var previous = FailedRun(RefreshJob.Roadworks);
		GivenLatest(previous, previous);

		var result = await Handler().Handle(Command(RefreshJob.Daily, previous.Id.Value), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.RetryMismatch);
	}

	/// <summary>
	/// Verifies that a retry of a run that does not exist is reported as not found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARetryOfAnUnknownRun_ShouldFailAsNotFound()
	{
		_ = runs.FindByIdAsync(Arg.Any<RefreshRunId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(null));

		var result = await Handler().Handle(Command(RefreshJob.Daily, Guid.NewGuid()), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.RunNotFound);
	}

	/// <summary>
	/// Verifies that a retry of a run that is still running is refused by the run itself.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARetryOfARunThatIsStillRunning_ShouldFail()
	{
		var running = RefreshTestData.RunOf(RefreshJob.Daily, clock);
		GivenLatest(running, running);

		var result = await Handler().Handle(Command(RefreshJob.Daily, running.Id.Value), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		await runs.DidNotReceive().AddAsync(Arg.Any<RefreshRun>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed save is returned.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheSaveFails_ShouldReturnTheFailure()
	{
		var failure = new Error("Test.SaveFailed", "The save failed.");
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(failure)));

		var result = await Handler().Handle(Command(RefreshJob.Daily, null), CancellationToken.None);

		result.Error.Should().Be(failure);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the handler under test.
	/// </summary>
	/// <returns>The handler.</returns>
	private StartRefreshRunCommandHandler Handler() => new(areas, runs, unitOfWork, clock);

	/// <summary>
	/// Builds the command.
	/// </summary>
	/// <param name="job">The job.</param>
	/// <param name="retryOf">The run to retry, if any.</param>
	/// <returns>The command.</returns>
	private static StartRefreshRunCommand Command(RefreshJob job, Guid? retryOf) => new(AreaCode.RegionValue, job, RunTrigger.Scheduled, RefreshTestData.Day, retryOf);

	/// <summary>
	/// Starts a run and fails it.
	/// </summary>
	/// <param name="job">The job of the run.</param>
	/// <returns>The failed run.</returns>
	private RefreshRun FailedRun(RefreshJob job)
	{
		var run = RefreshTestData.RunOf(job, clock);
		_ = run.Fail(FailureCode.Create("Refresh.Test").Value, clock);
		return run;
	}

	/// <summary>
	/// Makes the repository report a running run of the daily job.
	/// </summary>
	/// <param name="running">The running run.</param>
	private void GivenRunning(RefreshRun running)
	{
		_ = runs.ListRunningAsync(Arg.Any<AreaCode>(), RefreshJob.Daily, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RefreshRun>>([running]));
	}

	/// <summary>
	/// Makes the repository find a run by its identifier and report the latest run of the job.
	/// </summary>
	/// <param name="previous">The run to retry.</param>
	/// <param name="latest">The latest run of the job.</param>
	private void GivenLatest(RefreshRun previous, RefreshRun latest)
	{
		_ = runs.FindByIdAsync(previous.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(previous));
		_ = runs.FindLatestAsync(Arg.Any<AreaCode>(), Arg.Any<RefreshJob>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(latest));
	}
	#endregion
}
