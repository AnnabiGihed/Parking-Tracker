using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Commands.StopCarShare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Ends the share the account is part of, or removes its open code; without either there is nothing to do. It works also
///              while the shared car is switched off.
/// </summary>
public sealed class StopCarShareCommandHandler : ICommandHandler<StopCarShareCommand>
{
	#region Fields
	/// <summary>
	/// The shares.
	/// </summary>
	private readonly ICarShareRepository shares;

	/// <summary>
	/// The gate of the shares.
	/// </summary>
	private readonly CarShareGate gate;

	/// <summary>
	/// Holds the gate of each car and frees its occupied space.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces;

	/// <summary>
	/// Saves the change.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StopCarShareCommandHandler"/> class.
	/// </summary>
	/// <param name="shares">The shares.</param>
	/// <param name="gate">The gate of the shares.</param>
	/// <param name="spaces">Holds the gate of each car and frees its occupied space.</param>
	/// <param name="unitOfWork">Saves the change.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public StopCarShareCommandHandler(ICarShareRepository shares, CarShareGate gate, IOccupiedSpaceClaims spaces, IUnitOfWork unitOfWork)
	{
		ArgumentNullException.ThrowIfNull(shares);
		ArgumentNullException.ThrowIfNull(gate);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		this.shares = shares;
		this.gate = gate;
		this.spaces = spaces;
		this.unitOfWork = unitOfWork;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(StopCarShareCommand request, CancellationToken cancellationToken)
	{
		var accountId = new UserAccountId(request.AccountId);
		using var entry = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
		var share = await shares.FindByMemberAsync(accountId, cancellationToken).ConfigureAwait(false)
			?? await shares.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (share is null)
		{
			return Result.Success();
		}

		// Waits for a write of the car that was let in under the share.
		using var car = await spaces.EnterAsync(share.Id.Value, cancellationToken).ConfigureAwait(false);
		await shares.DeleteAsync(share, cancellationToken).ConfigureAwait(false);
		return await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
