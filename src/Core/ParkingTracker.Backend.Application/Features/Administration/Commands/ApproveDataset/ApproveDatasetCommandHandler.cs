using ParkingTracker.Backend.Application.Features.Administration.Errors;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.ApproveDataset;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ApproveDatasetCommand"/> (architecture 5.5, 5.6): the snapshot records the approval, the area of the
///              snapshot publishes it without asking the guard again, and the snapshot it replaces is superseded, all in one save with
///              the events the area raised, so nothing is half visible. A snapshot that is not rejected is a conflict; an unknown
///              snapshot or area is a not-found failure; a failure of the area, such as a verification moment that would move
///              back, leaves everything unsaved.
/// </summary>
public sealed class ApproveDatasetCommandHandler : ICommandHandler<ApproveDatasetCommand>
{
	#region Fields
	/// <summary>
	/// The dataset snapshots.
	/// </summary>
	private readonly IDatasetSnapshotRepository snapshots;

	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// Saves the snapshots, the area and its events.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApproveDatasetCommandHandler"/> class.
	/// </summary>
	/// <param name="snapshots">The dataset snapshots.</param>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="unitOfWork">Saves the snapshots, the area and its events.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ApproveDatasetCommandHandler(IDatasetSnapshotRepository snapshots, ICoverageAreaRepository areas, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(snapshots);
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.snapshots = snapshots;
		this.areas = areas;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(ApproveDatasetCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var snapshot = await snapshots.FindByIdAsync(new DatasetSnapshotId(request.SnapshotId), cancellationToken).ConfigureAwait(false);
		if (snapshot is null)
		{
			return Result.Failure(AdministrationErrors.SnapshotNotFound, ResultExceptionType.NotFound);
		}

		var area = await areas.FindByCodeAsync(snapshot.AreaCode, cancellationToken).ConfigureAwait(false);
		if (area is null)
		{
			return Result.Failure(PublicationErrors.AreaNotFound, ResultExceptionType.NotFound);
		}

		// Read before the area replaces the published snapshot, which updates the dataset in place.
		var replacedId = area.Datasets.FirstOrDefault(dataset => dataset.Source == snapshot.Source)?.SnapshotId;
		if (snapshot.Status == SnapshotStatus.Rejected && replacedId is not null)
		{
			var current = await snapshots.FindByIdAsync(replacedId, cancellationToken).ConfigureAwait(false);
			if (current is not null && snapshot.FetchedAtUtc < current.FetchedAtUtc)
			{
				return Result.Failure(AdministrationErrors.SnapshotOlderThanPublished, ResultExceptionType.Conflict);
			}
		}

		var approved = snapshot.ApprovePublication();
		if (approved.IsFailure)
		{
			return approved;
		}

		var published = area.PublishApprovedDataset(snapshot.Source, snapshot.Id, snapshot.RowCount, snapshot.ContentHash, clock.GetUtcNow());
		if (published.IsFailure)
		{
			return published;
		}

		await SupersedeAsync(replacedId, cancellationToken).ConfigureAwait(false);
		return await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Marks the snapshot that was published before as superseded.
	/// </summary>
	/// <param name="replacedId">The identifier of the snapshot that was published, or <see langword="null"/> for a first publication.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task that completes when the snapshot is marked.</returns>
	private async Task SupersedeAsync(DatasetSnapshotId? replacedId, CancellationToken cancellationToken)
	{
		if (replacedId is null)
		{
			return;
		}

		var replaced = await snapshots.FindByIdAsync(replacedId, cancellationToken).ConfigureAwait(false);
		if (replaced is { Status: SnapshotStatus.Published })
		{
			_ = replaced.MarkSuperseded();
		}
	}
	#endregion
}
