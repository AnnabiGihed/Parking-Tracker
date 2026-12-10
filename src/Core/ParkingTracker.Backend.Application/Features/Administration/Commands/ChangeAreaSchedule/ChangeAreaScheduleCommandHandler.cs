using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.ChangeAreaSchedule;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ChangeAreaScheduleCommand"/> (architecture 5.5): loads the area, lets it set the schedule and saves
///              it. The area raises <c>CoverageAreaScheduleChangedDomainEvent</c> only when the schedule changes, and the unit of
///              work writes it to the outbox in the same save, so the jobs host re-registers the recurring job. An unknown area is
///              a not-found failure; a job the area does not run, or a cron expression of the wrong shape, is a validation failure.
/// </summary>
public sealed class ChangeAreaScheduleCommandHandler : ICommandHandler<ChangeAreaScheduleCommand>
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// Saves the area and its event.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangeAreaScheduleCommandHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="unitOfWork">Saves the area and its event.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ChangeAreaScheduleCommandHandler(ICoverageAreaRepository areas, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.areas = areas;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(ChangeAreaScheduleCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var code = AreaCode.Create(request.AreaCode);
		if (code.IsFailure)
		{
			return Result.Failure(code.Error, code.ResultExceptionType);
		}

		var schedule = RefreshSchedule.Create(request.Cron, request.Enabled);
		if (schedule.IsFailure)
		{
			return Result.Failure(schedule.Error, schedule.ResultExceptionType);
		}

		var area = await areas.FindByCodeAsync(code.Value, cancellationToken).ConfigureAwait(false);
		if (area is null)
		{
			return Result.Failure(PublicationErrors.AreaNotFound, ResultExceptionType.NotFound);
		}

		var changed = area.ChangeSchedule(request.Job, schedule.Value, clock.GetUtcNow());
		return changed.IsFailure
			? changed
			: await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
