using ParkingTracker.Backend.Application.Features.Administration.Errors;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.DiscardDataset;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="DiscardDatasetCommand"/> (architecture 5.5): asks the snapshot whether it may be discarded (only a
///              rejected one may), deletes it and saves; the rows of the snapshot are removed by the cascade of the foreign key. An
///              unknown snapshot is a not-found failure and any other status is a conflict.
/// </summary>
public sealed class DiscardDatasetCommandHandler : ICommandHandler<DiscardDatasetCommand>
{
	#region Fields
	/// <summary>
	/// The dataset snapshots.
	/// </summary>
	private readonly IDatasetSnapshotRepository snapshots;

	/// <summary>
	/// Saves the deletion.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DiscardDatasetCommandHandler"/> class.
	/// </summary>
	/// <param name="snapshots">The dataset snapshots.</param>
	/// <param name="unitOfWork">Saves the deletion.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DiscardDatasetCommandHandler(IDatasetSnapshotRepository snapshots, IUnitOfWork unitOfWork)
	{
		ArgumentNullException.ThrowIfNull(snapshots);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		this.snapshots = snapshots;
		this.unitOfWork = unitOfWork;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(DiscardDatasetCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var snapshot = await snapshots.FindByIdAsync(new DatasetSnapshotId(request.SnapshotId), cancellationToken).ConfigureAwait(false);
		if (snapshot is null)
		{
			return Result.Failure(AdministrationErrors.SnapshotNotFound, ResultExceptionType.NotFound);
		}

		var discard = snapshot.Discard();
		if (discard.IsFailure)
		{
			return discard;
		}

		await snapshots.DeleteAsync(snapshot, cancellationToken).ConfigureAwait(false);
		return await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
