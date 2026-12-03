using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.FinishRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="FinishRefreshRunCommand"/> (architecture 5.6): completes the run against the required sources of its
///              job, where a source without a step counts as missing, and saves it with its success or failure event.
/// </summary>
public sealed class FinishRefreshRunCommandHandler : ICommandHandler<FinishRefreshRunCommand, FinishedRun>
{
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
	/// Initializes a new instance of the <see cref="FinishRefreshRunCommandHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="runs">The refresh runs.</param>
	/// <param name="unitOfWork">Saves the run.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public FinishRefreshRunCommandHandler(ICoverageAreaRepository areas, IRefreshRunRepository runs, IUnitOfWork unitOfWork, TimeProvider clock)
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
	public async Task<Result<FinishedRun>> Handle(FinishRefreshRunCommand request, CancellationToken cancellationToken)
	{
		var run = await runs.FindByIdAsync(new RefreshRunId(request.RunId), cancellationToken).ConfigureAwait(false);
		if (run is null)
		{
			return Result.Failure<FinishedRun>(PublicationErrors.RunNotFound, ResultExceptionType.NotFound);
		}

		var area = await areas.FindByCodeAsync(run.AreaCode, cancellationToken).ConfigureAwait(false);
		if (area is null)
		{
			return Result.Failure<FinishedRun>(PublicationErrors.AreaNotFound, ResultExceptionType.NotFound);
		}

		var required = area.RequiredSourcesOf(run.Job);
		if (required.IsFailure)
		{
			return Result.Failure<FinishedRun>(required.Error, required.ResultExceptionType);
		}

		var completion = run.Complete(required.Value, clock);
		if (completion.IsFailure)
		{
			return Result.Failure<FinishedRun>(completion.Error, completion.ResultExceptionType);
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<FinishedRun>(save.Error, save.ResultExceptionType) : Describe(run);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Describes how a finished run ended.
	/// </summary>
	/// <param name="run">The finished run.</param>
	/// <returns>The description.</returns>
	private static FinishedRun Describe(RefreshRun run)
	{
		var failures = run.Fetches.Where(fetch => fetch.FailureCode is not null).Select(fetch => fetch.FailureCode!).ToList();
		var rows = run.Fetches.ToDictionary(fetch => fetch.Source, fetch => fetch.Rows);
		return new FinishedRun(run.Status, run.FailureCode, failures, run.Attempt, rows);
	}
	#endregion
}
