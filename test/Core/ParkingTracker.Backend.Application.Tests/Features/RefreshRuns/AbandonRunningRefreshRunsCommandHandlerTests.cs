using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRunningRefreshRuns;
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
/// Purpose     : Unit tests for <see cref="AbandonRunningRefreshRunsCommandHandler"/> with the ports replaced: every run left
///              running is abandoned and saved once, nothing is saved when none is running, and a failed save is returned.
/// </summary>
public sealed class AbandonRunningRefreshRunsCommandHandlerTests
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
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that two running runs are both abandoned with the abandoned code and saved once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithTwoRunningRuns_ShouldAbandonBothAndSaveOnce()
	{
		var first = NewRun("bruxelles");
		var second = NewRun("region");
		_ = runs.ListRunningAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RefreshRun>>([first, second]));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));

		var result = await new AbandonRunningRefreshRunsCommandHandler(runs, unitOfWork, clock).Handle(new AbandonRunningRefreshRunsCommand(), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().Be(2);
		new[] { first, second }.Should().OnlyContain(run => run.Status == RunStatus.Abandoned && run.FailureCode == FailureCode.Abandoned);
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is saved when no run is running.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithNoRunningRun_ShouldNotSave()
	{
		_ = runs.ListRunningAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RefreshRun>>([]));

		var result = await new AbandonRunningRefreshRunsCommandHandler(runs, unitOfWork, clock).Handle(new AbandonRunningRefreshRunsCommand(), CancellationToken.None);

		result.Value.Should().Be(0);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed save is returned as the failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheSaveFails_ShouldReturnTheFailure()
	{
		var failure = new Error("Test.SaveFailed", "The save failed.");
		_ = runs.ListRunningAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RefreshRun>>([NewRun("bruxelles")]));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(failure)));

		var result = await new AbandonRunningRefreshRunsCommandHandler(runs, unitOfWork, clock).Handle(new AbandonRunningRefreshRunsCommand(), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(failure);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Starts a running run for an area.
	/// </summary>
	/// <param name="code">The code of the area.</param>
	/// <returns>The running run.</returns>
	private RefreshRun NewRun(string code)
	{
		return RefreshRun.Start(AreaCode.Create(code).Value, RefreshJob.Daily, RunTrigger.Scheduled, new DateOnly(2026, 12, 2), clock).Value;
	}
	#endregion
}
