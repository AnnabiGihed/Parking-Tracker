using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="EnsureCoverageAreasCommand"/> (architecture 5.6): creates each seeded area that is missing and
///              gives an area the default schedule of every job it has no schedule for. It never overwrites a schedule, because from
///              the admin app on the admin owns them, and it never deletes an area. Everything is saved once, at the end; a failure
///              on any seed is returned and nothing is saved.
/// </summary>
public sealed class EnsureCoverageAreasCommandHandler : ICommandHandler<EnsureCoverageAreasCommand, int>
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// Saves the areas.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="EnsureCoverageAreasCommandHandler"/> class.
	/// </summary>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="unitOfWork">Saves the areas.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public EnsureCoverageAreasCommandHandler(ICoverageAreaRepository areas, IUnitOfWork unitOfWork, TimeProvider clock)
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
	public async Task<Result<int>> Handle(EnsureCoverageAreasCommand request, CancellationToken cancellationToken)
	{
		var created = 0;
		foreach (var seed in request.Seeds)
		{
			var ensured = await EnsureAsync(seed, cancellationToken).ConfigureAwait(false);
			if (ensured.IsFailure)
			{
				return Result.Failure<int>(ensured.Error, ensured.ResultExceptionType);
			}

			created += ensured.Value ? 1 : 0;
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<int>(save.Error, save.ResultExceptionType) : created;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes sure one seeded area exists and has a schedule for each of its jobs.
	/// </summary>
	/// <param name="seed">The seed.</param>
	/// <param name="cancellationToken">Cancels the read and the staging.</param>
	/// <returns><see langword="true"/> when the area was created, <see langword="false"/> when it existed, or the failure.</returns>
	private async Task<Result<bool>> EnsureAsync(CoverageAreaSeed seed, CancellationToken cancellationToken)
	{
		var code = AreaCode.Create(seed.Code);
		if (code.IsFailure)
		{
			return Result.Failure<bool>(code.Error, code.ResultExceptionType);
		}

		var area = await areas.FindByCodeAsync(code.Value, cancellationToken).ConfigureAwait(false);
		var isNew = area is null;
		if (area is null)
		{
			var creation = CoverageArea.Create(code.Value, seed.Kind);
			if (creation.IsFailure)
			{
				return Result.Failure<bool>(creation.Error, creation.ResultExceptionType);
			}

			area = creation.Value;
			await areas.AddAsync(area, cancellationToken).ConfigureAwait(false);
		}

		foreach (var (job, schedule) in seed.Schedules.Where(entry => !area.Schedules.ContainsKey(entry.Key)))
		{
			var change = area.ChangeSchedule(job, schedule, clock.GetUtcNow());
			if (change.IsFailure)
			{
				return Result.Failure<bool>(change.Error, change.ResultExceptionType);
			}
		}

		return isNew;
	}
	#endregion
}
