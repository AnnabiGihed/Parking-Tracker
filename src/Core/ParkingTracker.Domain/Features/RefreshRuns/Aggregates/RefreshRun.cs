using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.Errors;
using ParkingTracker.Domain.Features.RefreshRuns.Events;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Domain.Primitives;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.RefreshRuns.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One attempt to refresh a coverage area for a scheduled date, with a step per source. It runs, then succeeds when
///              every required source was published or verified unchanged, fails, or is found abandoned after a host crash, and it
///              finishes once. A retry is a new run for the same scheduled date with the next attempt number, so every attempt
///              stays in the history. Moments and durations come from the <see cref="TimeProvider"/> the caller passes.
/// </summary>
public sealed class RefreshRun : AuditableAggregateRoot<RefreshRunId>
{
	#region Fields
	/// <summary>
	/// The steps of the run, one per source at most, in the order they were recorded.
	/// </summary>
	private readonly List<SourceFetch> fetches = [];
	#endregion

	#region Properties
	/// <summary>
	/// Gets the code of the refreshed area.
	/// </summary>
	public AreaCode AreaCode { get; private set; } = default!;

	/// <summary>
	/// Gets the refresh job of the area the run belongs to; a retry keeps it.
	/// </summary>
	public RefreshJob Job { get; private set; }

	/// <summary>
	/// Gets what started the run.
	/// </summary>
	public RunTrigger Trigger { get; private set; }

	/// <summary>
	/// Gets the attempt number for the scheduled date, from 1.
	/// </summary>
	public int Attempt { get; private set; }

	/// <summary>
	/// Gets the Brussels date the run refreshes the data for; retries keep it.
	/// </summary>
	public DateOnly ScheduledForDate { get; private set; }

	/// <summary>
	/// Gets the status of the run.
	/// </summary>
	public RunStatus Status { get; private set; }

	/// <summary>
	/// Gets when the run started and finished.
	/// </summary>
	public RunPeriod Period { get; private set; } = default!;

	/// <summary>
	/// Gets why the run failed or was abandoned, or <see langword="null"/> while it runs or after it succeeded.
	/// </summary>
	public FailureCode? FailureCode { get; private set; }

	/// <summary>
	/// Gets the steps of the run, one per source at most.
	/// </summary>
	public IReadOnlyCollection<SourceFetch> Fetches => fetches.AsReadOnly();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRun"/> class for the persistence layer.
	/// </summary>
	private RefreshRun()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RefreshRun"/> class.
	/// </summary>
	/// <param name="areaCode">The code of the refreshed area.</param>
	/// <param name="job">The refresh job of the area.</param>
	/// <param name="trigger">What started the run.</param>
	/// <param name="attempt">The attempt number.</param>
	/// <param name="scheduledForDate">The Brussels date the run is for.</param>
	/// <param name="startedAt">When the run started.</param>
	private RefreshRun(AreaCode areaCode, RefreshJob job, RunTrigger trigger, int attempt, DateOnly scheduledForDate, DateTimeOffset startedAt)
		: base(RefreshRunId.New())
	{
		AreaCode = areaCode;
		Job = job;
		Trigger = trigger;
		Attempt = attempt;
		ScheduledForDate = scheduledForDate;
		Status = RunStatus.Running;
		Period = RunPeriod.StartingAt(startedAt);
		RaiseDomainEvent(new RefreshRunStartedDomainEvent(Guid.NewGuid(), startedAt.UtcDateTime, Id.Value, areaCode.Value, trigger.ToString(), attempt));
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Starts the first attempt of a run, scheduled or asked for by an admin.
	/// </summary>
	/// <param name="areaCode">The code of the area to refresh.</param>
	/// <param name="job">The refresh job of the area the run belongs to.</param>
	/// <param name="trigger">What started the run: <see cref="RunTrigger.Scheduled"/> or <see cref="RunTrigger.Manual"/>.</param>
	/// <param name="scheduledForDate">The Brussels date the run refreshes the data for.</param>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>The running run, or a <see cref="RefreshRunErrors.RetryMustFollowRun"/> failure for the retry trigger.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="areaCode"/> or <paramref name="clock"/> is <see langword="null"/>.</exception>
	public static Result<RefreshRun> Start(AreaCode areaCode, RefreshJob job, RunTrigger trigger, DateOnly scheduledForDate, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areaCode);
		ArgumentNullException.ThrowIfNull(clock);
		if (trigger == RunTrigger.Retry)
		{
			return Result.Failure<RefreshRun>(RefreshRunErrors.RetryMustFollowRun);
		}

		return new RefreshRun(areaCode, job, trigger, 1, scheduledForDate, clock.GetUtcNow());
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Starts the next attempt of a failed or abandoned run: a new run for the same area and scheduled date.
	/// </summary>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>The new running run, or a <see cref="RefreshRunErrors.RetryNotAllowed"/> conflict when this run is running or
	/// succeeded.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="clock"/> is <see langword="null"/>.</exception>
	public Result<RefreshRun> Retry(TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(clock);
		if (Status is not (RunStatus.Failed or RunStatus.Abandoned))
		{
			return Result.Failure<RefreshRun>(RefreshRunErrors.RetryNotAllowed(Status), ResultExceptionType.Conflict);
		}

		return new RefreshRun(AreaCode, Job, RunTrigger.Retry, Attempt + 1, ScheduledForDate, clock.GetUtcNow());
	}

	/// <summary>
	/// Records the step of one source; its duration runs from when the job started the fetch to now on the clock.
	/// </summary>
	/// <param name="report">What the job reported.</param>
	/// <param name="fetchStartedAt">When the job started fetching the source, read from the same clock.</param>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>The step, or a conflict when the run finished (<see cref="RefreshRunErrors.AlreadyFinished"/>) or already has a
	/// step for the source (<see cref="RefreshRunErrors.SourceAlreadyRecorded"/>).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="report"/> or <paramref name="clock"/> is <see langword="null"/>.</exception>
	public Result<SourceFetch> RecordFetch(SourceFetchReport report, DateTimeOffset fetchStartedAt, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(report);
		ArgumentNullException.ThrowIfNull(clock);
		if (Status != RunStatus.Running)
		{
			return Result.Failure<SourceFetch>(RefreshRunErrors.AlreadyFinished(Status), ResultExceptionType.Conflict);
		}

		if (fetches.Exists(fetch => fetch.Source == report.Source))
		{
			return Result.Failure<SourceFetch>(RefreshRunErrors.SourceAlreadyRecorded(report.Source), ResultExceptionType.Conflict);
		}

		var duration = clock.GetUtcNow() - fetchStartedAt;
		var fetch = SourceFetch.Record(report, duration < TimeSpan.Zero ? TimeSpan.Zero : duration);
		fetches.Add(fetch);
		Version++;
		return fetch;
	}

	/// <summary>
	/// Finishes the run once every source was tried: it succeeds when each required source has a published or unchanged step, and
	/// fails otherwise with the code of the first required source that did not, in source order.
	/// </summary>
	/// <param name="requiredSources">The sources the job of the area must publish or verify.</param>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>The final status, <see cref="RunStatus.Succeeded"/> or <see cref="RunStatus.Failed"/>; a
	/// <see cref="RefreshRunErrors.RequiredSourcesEmpty"/> validation failure; or a <see cref="RefreshRunErrors.AlreadyFinished"/>
	/// conflict.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="requiredSources"/> or <paramref name="clock"/> is <see langword="null"/>.</exception>
	public Result<RunStatus> Complete(IReadOnlyCollection<SourceKind> requiredSources, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(requiredSources);
		ArgumentNullException.ThrowIfNull(clock);
		if (requiredSources.Count == 0)
		{
			return Result.Failure<RunStatus>(RefreshRunErrors.RequiredSourcesEmpty);
		}

		if (Status != RunStatus.Running)
		{
			return Result.Failure<RunStatus>(RefreshRunErrors.AlreadyFinished(Status), ResultExceptionType.Conflict);
		}

		var failure = requiredSources.Order().Select(FailureOf).FirstOrDefault(code => code is not null);
		if (failure is not null)
		{
			FinishAsFailed(RunStatus.Failed, failure, clock);
			return RunStatus.Failed;
		}

		Status = RunStatus.Succeeded;
		Period = Period.FinishingAt(clock.GetUtcNow());
		RaiseDomainEvent(new RefreshRunSucceededDomainEvent(Guid.NewGuid(), Period.FinishedAtUtc!.Value, Id.Value, AreaCode.Value, Attempt));
		return RunStatus.Succeeded;
	}

	/// <summary>
	/// Fails the run for a reason outside the steps, such as an exception in the job.
	/// </summary>
	/// <param name="failureCode">Why the run failed.</param>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>Success, or a <see cref="RefreshRunErrors.AlreadyFinished"/> conflict.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="failureCode"/> or <paramref name="clock"/> is <see langword="null"/>.</exception>
	public Result Fail(FailureCode failureCode, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(failureCode);
		ArgumentNullException.ThrowIfNull(clock);
		return FinishOnce(RunStatus.Failed, failureCode, clock);
	}

	/// <summary>
	/// Marks a run left running by a host that stopped, found when the jobs host starts again.
	/// </summary>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>Success, or a <see cref="RefreshRunErrors.AlreadyFinished"/> conflict.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="clock"/> is <see langword="null"/>.</exception>
	public Result Abandon(TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(clock);
		return FinishOnce(RunStatus.Abandoned, FailureCode.Abandoned, clock);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads why a required source keeps the run from succeeding.
	/// </summary>
	/// <param name="source">The required source.</param>
	/// <returns>The code of its failed or rejected step, <see cref="FailureCode.SourceMissing"/> when it has no step, or
	/// <see langword="null"/> when it was published or unchanged.</returns>
	private FailureCode? FailureOf(SourceKind source)
	{
		var fetch = fetches.Find(candidate => candidate.Source == source);
		return fetch switch
		{
			null => FailureCode.SourceMissing,
			{ Outcome: StepOutcome.Published or StepOutcome.Unchanged } => null,
			_ => fetch.FailureCode,
		};
	}

	/// <summary>
	/// Ends a running run as failed or abandoned, refusing a run that already finished.
	/// </summary>
	/// <param name="status">The final status.</param>
	/// <param name="failureCode">Why the run ended.</param>
	/// <param name="clock">The clock of the run.</param>
	/// <returns>Success, or a <see cref="RefreshRunErrors.AlreadyFinished"/> conflict.</returns>
	private Result FinishOnce(RunStatus status, FailureCode failureCode, TimeProvider clock)
	{
		if (Status != RunStatus.Running)
		{
			return Result.Failure(RefreshRunErrors.AlreadyFinished(Status), ResultExceptionType.Conflict);
		}

		FinishAsFailed(status, failureCode, clock);
		return Result.Success();
	}

	/// <summary>
	/// Ends the run as failed or abandoned and raises <see cref="RefreshRunFailedDomainEvent"/>.
	/// </summary>
	/// <param name="status">The final status.</param>
	/// <param name="failureCode">Why the run ended.</param>
	/// <param name="clock">The clock of the run.</param>
	private void FinishAsFailed(RunStatus status, FailureCode failureCode, TimeProvider clock)
	{
		Status = status;
		FailureCode = failureCode;
		Period = Period.FinishingAt(clock.GetUtcNow());
		RaiseDomainEvent(new RefreshRunFailedDomainEvent(Guid.NewGuid(), Period.FinishedAtUtc!.Value, Id.Value, AreaCode.Value, Attempt, failureCode.Value));
	}
	#endregion
}
