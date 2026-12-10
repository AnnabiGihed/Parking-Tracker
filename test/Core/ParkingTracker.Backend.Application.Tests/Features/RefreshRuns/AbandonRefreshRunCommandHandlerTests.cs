using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRefreshRun;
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
/// Purpose     : Unit tests for <see cref="AbandonRefreshRunCommandHandler"/> with the ports replaced: a running run is abandoned and saved,
///              a run that has ended is left alone, an unknown run is not found, and a failed save is returned.
/// </summary>
public sealed class AbandonRefreshRunCommandHandlerTests
{
	#region Fields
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

	#region Handle Tests
	/// <summary>
	/// Verifies that a running run is abandoned with the abandoned code and saved once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARunningRun_ShouldAbandonAndSaveIt()
	{
		var run = Found(RefreshTestData.RunOf(RefreshJob.Daily, clock));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));

		var result = await Handler().Handle(new AbandonRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Value.Should().BeTrue();
		run.Status.Should().Be(RunStatus.Abandoned);
		run.FailureCode.Should().Be(FailureCode.Abandoned);
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a run that has ended is not touched and nothing is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithARunThatEnded_ShouldReturnFalseAndNotSave()
	{
		var run = Found(RefreshTestData.RunOf(RefreshJob.Daily, clock));
		_ = run.Fail(FailureCode.Create("Refresh.Test").Value, clock);

		var result = await Handler().Handle(new AbandonRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Value.Should().BeFalse();
		run.Status.Should().Be(RunStatus.Failed);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an unknown run is reported as not found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAnUnknownRun_ShouldFailAsNotFound()
	{
		_ = runs.FindByIdAsync(Arg.Any<RefreshRunId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(null));

		var result = await Handler().Handle(new AbandonRefreshRunCommand(Guid.NewGuid()), CancellationToken.None);

		result.Error.Should().Be(PublicationErrors.RunNotFound);
		result.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
	}

	/// <summary>
	/// Verifies that a failed save is returned.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheSaveFails_ShouldReturnTheFailure()
	{
		var failure = new Error("Test.SaveFailed", "The save failed.");
		var run = Found(RefreshTestData.RunOf(RefreshJob.Daily, clock));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(failure)));

		var result = await Handler().Handle(new AbandonRefreshRunCommand(run.Id.Value), CancellationToken.None);

		result.Error.Should().Be(failure);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the handler under test.
	/// </summary>
	/// <returns>The handler.</returns>
	private AbandonRefreshRunCommandHandler Handler() => new(runs, unitOfWork, clock);

	/// <summary>
	/// Makes the repository find a run.
	/// </summary>
	/// <param name="run">The run.</param>
	/// <returns>The same run.</returns>
	private RefreshRun Found(RefreshRun run)
	{
		_ = runs.FindByIdAsync(run.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshRun?>(run));
		return run;
	}
	#endregion
}
