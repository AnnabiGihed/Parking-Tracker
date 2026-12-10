using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="AbandonRefreshRunCommand"/> (architecture 5.6): loads the run and, when it is still running, lets it
///              abandon itself and saves it. A run that has already ended is left as it is and the answer is
///              <see langword="false"/>; an unknown run is a not-found failure.
/// </summary>
public sealed class AbandonRefreshRunCommandHandler : ICommandHandler<AbandonRefreshRunCommand, bool>
{
	#region Fields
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
	/// Initializes a new instance of the <see cref="AbandonRefreshRunCommandHandler"/> class.
	/// </summary>
	/// <param name="runs">The refresh runs.</param>
	/// <param name="unitOfWork">Saves the run.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AbandonRefreshRunCommandHandler(IRefreshRunRepository runs, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(runs);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.runs = runs;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Abandons the run when it is running.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task with <see langword="true"/> when the run was abandoned, <see langword="false"/> when it had ended, or a failure.</returns>
	public async Task<Result<bool>> Handle(AbandonRefreshRunCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var run = await runs.FindByIdAsync(new RefreshRunId(request.RunId), cancellationToken).ConfigureAwait(false);
		if (run is null)
		{
			return Result.Failure<bool>(PublicationErrors.RunNotFound, ResultExceptionType.NotFound);
		}

		if (run.Status != RunStatus.Running)
		{
			return false;
		}

		var abandoned = run.Abandon(clock);
		if (abandoned.IsFailure)
		{
			return Result.Failure<bool>(abandoned.Error, abandoned.ResultExceptionType);
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		if (save.IsFailure)
		{
			return Result.Failure<bool>(save.Error, save.ResultExceptionType);
		}

		return Result.Success(true);
	}
	#endregion
}
