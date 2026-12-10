using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.RequestRefresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="RequestRefreshCommand"/> (architecture 5.5): loads the area, lets it raise
///              <c>RefreshRequestedDomainEvent</c> for the job and saves; the unit of work writes the event to the outbox in the same
///              save, and the jobs host starts the run when it drains it. It starts no run itself. Whether the request was seen
///              before is decided by the idempotency behavior in front of this handler, so the handler never runs twice for one
///              request identifier. An unknown area is a not-found failure and a job the area does not run is a validation failure.
/// </summary>
public sealed class RequestRefreshCommandHandler : ICommandHandler<RequestRefreshCommand>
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
	/// Initializes a new instance of the <see cref="RequestRefreshCommandHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="unitOfWork">Saves the area and its event.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RequestRefreshCommandHandler(ICoverageAreaRepository areas, IUnitOfWork unitOfWork, TimeProvider clock)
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
	public async Task<Result> Handle(RequestRefreshCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var code = AreaCode.Create(request.AreaCode);
		if (code.IsFailure)
		{
			return Result.Failure(code.Error, code.ResultExceptionType);
		}

		var area = await areas.FindByCodeAsync(code.Value, cancellationToken).ConfigureAwait(false);
		if (area is null)
		{
			return Result.Failure(PublicationErrors.AreaNotFound, ResultExceptionType.NotFound);
		}

		var requested = area.RequestRefresh(request.Job, clock.GetUtcNow());
		return requested.IsFailure
			? requested
			: await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
