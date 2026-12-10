using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="StartRefreshRunCommand"/> (architecture 5.6). A job never has two runs at once. A retry must be of
///              the latest run of its job, so a run is retried once and an hour that the next run already replaced is not retried
///              (the domain refuses a run that succeeded or still runs). The new run is saved with its start event.
/// </summary>
public sealed class StartRefreshRunCommandHandler : ICommandHandler<StartRefreshRunCommand, StartedRun>
{
	#region Static Instances
	/// <summary>
	/// How long a run may stay running before the next start of its job abandons it: two hours, far above the longest refresh.
	/// </summary>
	public static readonly TimeSpan DefaultStuckAfter = TimeSpan.FromHours(2);
	#endregion

	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// The refresh runs.
	/// </summary>
	private readonly IRefreshRunRepository runs;

	/// <summary>
	/// Saves the run.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StartRefreshRunCommandHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="runs">The refresh runs.</param>
	/// <param name="unitOfWork">Saves the run.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public StartRefreshRunCommandHandler(ICoverageAreaRepository areas, IRefreshRunRepository runs, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(runs);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.runs = runs;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<StartedRun>> Handle(StartRefreshRunCommand request, CancellationToken cancellationToken)
	{
		var code = AreaCode.Create(request.AreaCode);
		if (code.IsFailure)
		{
			return Result.Failure<StartedRun>(code.Error, code.ResultExceptionType);
		}

		var area = await areas.FindByCodeAsync(code.Value, cancellationToken).ConfigureAwait(false);
		if (area is null)
		{
			return Result.Failure<StartedRun>(PublicationErrors.AreaNotFound, ResultExceptionType.NotFound);
		}

		var required = area.RequiredSourcesOf(request.Job);
		if (required.IsFailure)
		{
			return Result.Failure<StartedRun>(required.Error, required.ResultExceptionType);
		}

		if (await AnotherRunIsRunningAsync(code.Value, request, cancellationToken).ConfigureAwait(false))
		{
			return Result.Failure<StartedRun>(PublicationErrors.AlreadyRunning, ResultExceptionType.Conflict);
		}

		var started = await CreateRunAsync(request, area, cancellationToken).ConfigureAwait(false);
		if (started.IsFailure)
		{
			return Result.Failure<StartedRun>(started.Error, started.ResultExceptionType);
		}

		var run = started.Value;
		await runs.AddAsync(run, cancellationToken).ConfigureAwait(false);
		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure
			? Result.Failure<StartedRun>(save.Error, save.ResultExceptionType)
			: new StartedRun(run.Id.Value, run.Attempt, required.Value);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a run of the same area and job is still running, after abandoning those that have been running for longer than the stuck age.
	/// </summary>
	/// <param name="code">The area.</param>
	/// <param name="request">The command.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with <see langword="true"/> when a run that is not stuck is running.</returns>
	private async Task<bool> AnotherRunIsRunningAsync(AreaCode code, StartRefreshRunCommand request, CancellationToken cancellationToken)
	{
		var running = await runs.ListRunningAsync(code, request.Job, cancellationToken).ConfigureAwait(false);
		var stuckBefore = clock.GetUtcNow().UtcDateTime - (request.StuckAfter ?? DefaultStuckAfter);
		var live = false;
		foreach (var run in running)
		{
			if (run.Period.StartedAtUtc < stuckBefore)
			{
				_ = run.Abandon(clock);
			}
			else
			{
				live = true;
			}
		}

		return live;
	}

	/// <summary>
	/// Creates the first attempt, or the retry of the latest run of the job.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <param name="area">The area of the run.</param>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>The new run, or the failure.</returns>
	private async Task<Result<RefreshRun>> CreateRunAsync(StartRefreshRunCommand request, CoverageArea area, CancellationToken cancellationToken)
	{
		if (request.RetryOfRunId is not { } retryOf)
		{
			return RefreshRun.Start(area.Code, request.Job, request.Trigger, request.ScheduledForDate, clock);
		}

		var previous = await runs.FindByIdAsync(new RefreshRunId(retryOf), cancellationToken).ConfigureAwait(false);
		if (previous is null)
		{
			return Result.Failure<RefreshRun>(PublicationErrors.RunNotFound, ResultExceptionType.NotFound);
		}

		if (previous.AreaCode != area.Code || previous.Job != request.Job)
		{
			return Result.Failure<RefreshRun>(PublicationErrors.RetryMismatch, ResultExceptionType.Conflict);
		}

		var latest = await runs.FindLatestAsync(area.Code, request.Job, cancellationToken).ConfigureAwait(false);
		return latest is null || latest.Id != previous.Id
			? Result.Failure<RefreshRun>(PublicationErrors.RetrySuperseded, ResultExceptionType.Conflict)
			: previous.Retry(clock);
	}
	#endregion
}
