using ParkingTracker.Backend.Application.Features.RefreshRuns.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRunningRefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="AbandonRunningRefreshRunsCommand"/> (architecture 5.6): loads the runs left running and lets each
///              one abandon itself, which raises its failure event for the outbox. Nothing is saved when no run is running. A run
///              that cannot be abandoned is returned as the failure, and nothing is saved.
/// </summary>
public sealed class AbandonRunningRefreshRunsCommandHandler : ICommandHandler<AbandonRunningRefreshRunsCommand, int>
{
	#region Fields
	/// <summary>
	/// The refresh runs.
	/// </summary>
	private readonly IRefreshRunRepository runs;

	/// <summary>
	/// Saves the abandoned runs.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AbandonRunningRefreshRunsCommandHandler"/> class.
	/// </summary>
	/// <param name="runs">The refresh runs.</param>
	/// <param name="unitOfWork">Saves the abandoned runs.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AbandonRunningRefreshRunsCommandHandler(IRefreshRunRepository runs, IUnitOfWork unitOfWork, TimeProvider clock)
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
	/// <inheritdoc />
	public async Task<Result<int>> Handle(AbandonRunningRefreshRunsCommand request, CancellationToken cancellationToken)
	{
		var running = await runs.ListRunningAsync(cancellationToken).ConfigureAwait(false);
		if (running.Count == 0)
		{
			return 0;
		}

		foreach (var run in running)
		{
			var abandoned = run.Abandon(clock);
			if (abandoned.IsFailure)
			{
				return Result.Failure<int>(abandoned.Error, abandoned.ResultExceptionType);
			}
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<int>(save.Error, save.ResultExceptionType) : running.Count;
	}
	#endregion
}
