using Microsoft.Extensions.Time.Testing;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.Errors;
using ParkingTracker.Domain.Features.RefreshRuns.Events;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Tests.Features.RefreshRuns.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="RefreshRun"/>: the state machine (running, succeeded, failed, abandoned, finished once),
///              the steps and their durations from the clock, the required sources, and retries as new runs with the next attempt.
/// </summary>
public sealed class RefreshRunTests
{
	#region Static Instances
	/// <summary>
	/// The moment the runs start.
	/// </summary>
	private static readonly DateTimeOffset Start = new(2026, 12, 1, 2, 30, 0, TimeSpan.Zero);

	/// <summary>
	/// The Brussels date the runs are for.
	/// </summary>
	private static readonly DateOnly Today = new(2026, 12, 1);

	/// <summary>
	/// The sources the test runs require.
	/// </summary>
	private static readonly SourceKind[] Required = [SourceKind.Zones, SourceKind.Spaces];
	#endregion

	#region Start Tests
	/// <summary>
	/// Verifies that a run starts running as attempt 1 and announces it.
	/// </summary>
	[Fact]
	public void Start_Scheduled_ShouldRunAsFirstAttempt()
	{
		var clock = new FakeTimeProvider(Start);

		var run = RefreshRun.Start(Area(), RefreshJob.Daily, RunTrigger.Scheduled, Today, clock).Value;

		run.Status.Should().Be(RunStatus.Running);
		run.Attempt.Should().Be(1);
		run.ScheduledForDate.Should().Be(Today);
		run.Period.StartedAtUtc.Should().Be(Start.UtcDateTime);
		run.Period.FinishedAtUtc.Should().BeNull();
		var started = run.GetDomainEvents().OfType<RefreshRunStartedDomainEvent>().Should().ContainSingle().Subject;
		started.Attempt.Should().Be(1);
		started.Trigger.Should().Be(nameof(RunTrigger.Scheduled));
	}

	/// <summary>
	/// Verifies that a run cannot start with the retry trigger.
	/// </summary>
	[Fact]
	public void Start_RetryTrigger_ShouldFail()
	{
		RefreshRun.Start(Area(), RefreshJob.Daily, RunTrigger.Retry, Today, new FakeTimeProvider(Start)).Error.Should().Be(RefreshRunErrors.RetryMustFollowRun);
	}

	/// <summary>
	/// Verifies that a run keeps the job it was started for and that a retry keeps it too.
	/// </summary>
	[Fact]
	public void StartAndRetry_ShouldKeepTheJob()
	{
		var clock = new FakeTimeProvider(Start);
		var run = RefreshRun.Start(Area(), RefreshJob.Roadworks, RunTrigger.Scheduled, Today, clock).Value;
		run.Fail(FailureCode.SourceMissing, clock).IsSuccess.Should().BeTrue();

		var retry = run.Retry(clock).Value;

		run.Job.Should().Be(RefreshJob.Roadworks);
		retry.Job.Should().Be(RefreshJob.Roadworks);
	}
	#endregion

	#region Step Tests
	/// <summary>
	/// Verifies that a step keeps the report and measures its duration on the clock of the run.
	/// </summary>
	[Fact]
	public void RecordFetch_Published_ShouldMeasureDurationFromClock()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);
		var fetchStartedAt = clock.GetUtcNow();
		var snapshot = DatasetSnapshotId.New();
		clock.Advance(TimeSpan.FromSeconds(42));

		var fetch = run.RecordFetch(SourceFetchReport.Published(SourceKind.Zones, snapshot, Volume(12, 3400, 1_048_576)), fetchStartedAt, clock).Value;

		fetch.Duration.Should().Be(TimeSpan.FromSeconds(42));
		fetch.Outcome.Should().Be(StepOutcome.Published);
		fetch.Requests.Should().Be(12);
		fetch.Rows.Should().Be(3400);
		fetch.Bytes.Should().Be(1_048_576);
		fetch.SnapshotId.Should().Be(snapshot);
		fetch.FailureCode.Should().BeNull();
		run.Fetches.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a second step for the same source is refused.
	/// </summary>
	[Fact]
	public void RecordFetch_SameSourceTwice_ShouldConflict()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);
		run.RecordFetch(Published(SourceKind.Zones), clock.GetUtcNow(), clock);

		var second = run.RecordFetch(Published(SourceKind.Zones), clock.GetUtcNow(), clock);

		second.Error.Should().Be(RefreshRunErrors.SourceAlreadyRecorded(SourceKind.Zones));
		second.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
	}

	/// <summary>
	/// Verifies that a failure message is trimmed and cut to 500 characters, and a negative volume refused.
	/// </summary>
	[Fact]
	public void SourceFetchReport_Failed_ShouldShortenMessage()
	{
		var report = SourceFetchReport.Failed(SourceKind.Zones, FetchVolume.None, Code("ParkingBrussels.Timeout"), "  " + new string('x', 600));

		report.FailureMessage.Should().HaveLength(SourceFetchReport.MaximumMessageLength);
		report.SnapshotId.Should().BeNull();
		FetchVolume.Create(-1, 0, 0).Error.Should().Be(RefreshRunErrors.VolumeInvalid);
	}
	#endregion

	#region Completion Tests
	/// <summary>
	/// Verifies that a run with every required source published or unchanged succeeds once and announces it.
	/// </summary>
	[Fact]
	public void Complete_AllRequiredPublishedOrUnchanged_ShouldSucceed()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);
		run.RecordFetch(Published(SourceKind.Zones), clock.GetUtcNow(), clock);
		run.RecordFetch(SourceFetchReport.Unchanged(SourceKind.Spaces, DatasetSnapshotId.New(), FetchVolume.None), clock.GetUtcNow(), clock);
		clock.Advance(TimeSpan.FromMinutes(7));

		var status = run.Complete(Required, clock);

		status.Value.Should().Be(RunStatus.Succeeded);
		run.Status.Should().Be(RunStatus.Succeeded);
		run.Period.Duration.Should().Be(TimeSpan.FromMinutes(7));
		run.FailureCode.Should().BeNull();
		run.GetDomainEvents().OfType<RefreshRunSucceededDomainEvent>().Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a rejected required source fails the run with its code.
	/// </summary>
	[Fact]
	public void Complete_RequiredSourceRejected_ShouldFailWithItsCode()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);
		run.RecordFetch(Published(SourceKind.Zones), clock.GetUtcNow(), clock);
		run.RecordFetch(SourceFetchReport.Rejected(SourceKind.Spaces, DatasetSnapshotId.New(), FetchVolume.None, FailureCode.GuardRejected, "dropped"), clock.GetUtcNow(), clock);

		var status = run.Complete(Required, clock);

		status.Value.Should().Be(RunStatus.Failed);
		run.FailureCode.Should().Be(FailureCode.GuardRejected);
		run.GetDomainEvents().OfType<RefreshRunFailedDomainEvent>().Should().ContainSingle()
			.Which.FailureCode.Should().Be(FailureCode.GuardRejectedValue);
	}

	/// <summary>
	/// Verifies that a required source without a step fails the run as missing, while an optional failed source does not count.
	/// </summary>
	[Fact]
	public void Complete_RequiredSourceWithoutStep_ShouldFailAsMissing()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);
		run.RecordFetch(Published(SourceKind.Zones), clock.GetUtcNow(), clock);
		run.RecordFetch(SourceFetchReport.Failed(SourceKind.Mailles, FetchVolume.None, Code("ParkingBrussels.Timeout"), null), clock.GetUtcNow(), clock);

		run.Complete(Required, clock).Value.Should().Be(RunStatus.Failed);

		run.FailureCode.Should().Be(FailureCode.SourceMissing);
	}

	/// <summary>
	/// Verifies that a finished run refuses to finish again, to fail, to be abandoned or to record a step.
	/// </summary>
	[Fact]
	public void FinishedRun_AnyChange_ShouldConflict()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);
		run.RecordFetch(Published(SourceKind.Zones), clock.GetUtcNow(), clock);
		run.RecordFetch(Published(SourceKind.Spaces), clock.GetUtcNow(), clock);
		run.Complete(Required, clock);

		run.Complete(Required, clock).Error.Should().Be(RefreshRunErrors.AlreadyFinished(RunStatus.Succeeded));
		run.Fail(Code("ParkingBrussels.Timeout"), clock).ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		run.Abandon(clock).IsFailure.Should().BeTrue();
		run.RecordFetch(Published(SourceKind.Mailles), clock.GetUtcNow(), clock).IsFailure.Should().BeTrue();
		run.Status.Should().Be(RunStatus.Succeeded);
	}

	/// <summary>
	/// Verifies that an empty set of required sources is refused.
	/// </summary>
	[Fact]
	public void Complete_NoRequiredSources_ShouldFail()
	{
		var clock = new FakeTimeProvider(Start);

		Running(clock).Complete([], clock).Error.Should().Be(RefreshRunErrors.RequiredSourcesEmpty);
	}

	/// <summary>
	/// Verifies that a run failed by the job keeps the code and announces it.
	/// </summary>
	[Fact]
	public void Fail_Running_ShouldFailWithCode()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);

		run.Fail(Code("Refresh.UnexpectedError"), clock).IsSuccess.Should().BeTrue();

		run.Status.Should().Be(RunStatus.Failed);
		run.FailureCode!.Value.Should().Be("Refresh.UnexpectedError");
		run.GetDomainEvents().OfType<RefreshRunFailedDomainEvent>().Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a run found running at start is abandoned with its code and finish moment.
	/// </summary>
	[Fact]
	public void Abandon_Running_ShouldAbandon()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);
		clock.Advance(TimeSpan.FromHours(1));

		run.Abandon(clock).IsSuccess.Should().BeTrue();

		run.Status.Should().Be(RunStatus.Abandoned);
		run.FailureCode.Should().Be(FailureCode.Abandoned);
		run.Period.FinishedAtUtc.Should().Be(Start.AddHours(1).UtcDateTime);
	}
	#endregion

	#region Retry Tests
	/// <summary>
	/// Verifies that a retry of a failed or abandoned run is a new run with the same date and the next attempt.
	/// </summary>
	/// <param name="abandon">Whether the first run is abandoned rather than failed.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Retry_FailedOrAbandoned_ShouldStartNextAttempt(bool abandon)
	{
		var clock = new FakeTimeProvider(Start);
		var first = Running(clock);
		var ended = abandon ? first.Abandon(clock) : first.Fail(Code("ParkingBrussels.Timeout"), clock);
		ended.IsSuccess.Should().BeTrue();
		clock.Advance(TimeSpan.FromMinutes(5));

		var retry = first.Retry(clock).Value;

		retry.Id.Should().NotBe(first.Id);
		retry.Trigger.Should().Be(RunTrigger.Retry);
		retry.Attempt.Should().Be(2);
		retry.ScheduledForDate.Should().Be(first.ScheduledForDate);
		retry.AreaCode.Should().Be(first.AreaCode);
		retry.Status.Should().Be(RunStatus.Running);
		retry.Period.StartedAtUtc.Should().Be(Start.AddMinutes(5).UtcDateTime);
		retry.Fail(Code("ParkingBrussels.Timeout"), clock);
		retry.Retry(clock).Value.Attempt.Should().Be(3);
	}

	/// <summary>
	/// Verifies that a running or succeeded run is not retried.
	/// </summary>
	[Fact]
	public void Retry_RunningOrSucceeded_ShouldConflict()
	{
		var clock = new FakeTimeProvider(Start);
		var run = Running(clock);

		run.Retry(clock).Error.Should().Be(RefreshRunErrors.RetryNotAllowed(RunStatus.Running));
		run.RecordFetch(Published(SourceKind.Zones), clock.GetUtcNow(), clock);
		run.RecordFetch(Published(SourceKind.Spaces), clock.GetUtcNow(), clock);
		run.Complete(Required, clock);
		run.Retry(clock).ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the code of the test area.
	/// </summary>
	/// <returns>The code.</returns>
	private static AreaCode Area() => AreaCode.Create("ixelles").Value;

	/// <summary>
	/// Starts a scheduled run on a clock.
	/// </summary>
	/// <param name="clock">The clock.</param>
	/// <returns>The running run.</returns>
	private static RefreshRun Running(TimeProvider clock) => RefreshRun.Start(Area(), RefreshJob.Daily, RunTrigger.Scheduled, Today, clock).Value;

	/// <summary>
	/// Creates a failure code that is known to be valid.
	/// </summary>
	/// <param name="text">The code.</param>
	/// <returns>The failure code.</returns>
	private static FailureCode Code(string text) => FailureCode.Create(text).Value;

	/// <summary>
	/// Creates a fetch volume that is known to be valid.
	/// </summary>
	/// <param name="requests">The requests.</param>
	/// <param name="rows">The rows.</param>
	/// <param name="bytes">The bytes.</param>
	/// <returns>The volume.</returns>
	private static FetchVolume Volume(int requests, int rows, long bytes) => FetchVolume.Create(requests, rows, bytes).Value;

	/// <summary>
	/// Creates the report of a published source.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The report.</returns>
	private static SourceFetchReport Published(SourceKind source) => SourceFetchReport.Published(source, DatasetSnapshotId.New(), FetchVolume.None);
	#endregion
}
