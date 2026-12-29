using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Commands.CreateCarShareCode;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes a code that lets a second account join the car, in place of an earlier one.
/// </summary>
public sealed class CreateCarShareCodeCommandHandler : ICommandHandler<CreateCarShareCodeCommand, CarShareCodeResponse>
{
	#region Fields
	/// <summary>
	/// The shares.
	/// </summary>
	private readonly ICarShareRepository shares;

	/// <summary>
	/// The setting of the shared car.
	/// </summary>
	private readonly ICarSharingSettings settings;

	/// <summary>
	/// The gate of the shares.
	/// </summary>
	private readonly CarShareGate gate;

	/// <summary>
	/// Saves the change.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CreateCarShareCodeCommandHandler"/> class.
	/// </summary>
	/// <param name="shares">The shares.</param>
	/// <param name="settings">The setting of the shared car.</param>
	/// <param name="gate">The gate of the shares.</param>
	/// <param name="unitOfWork">Saves the change.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CreateCarShareCodeCommandHandler(ICarShareRepository shares, ICarSharingSettings settings, CarShareGate gate, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(shares);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(gate);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.shares = shares;
		this.settings = settings;
		this.gate = gate;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CarShareCodeResponse>> Handle(CreateCarShareCodeCommand request, CancellationToken cancellationToken)
	{
		if (!settings.Enabled)
		{
			return Result.Failure<CarShareCodeResponse>(CarShareErrors.SwitchedOff, ResultExceptionType.NotFound);
		}

		var accountId = new UserAccountId(request.AccountId);
		using var entry = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
		if (await shares.FindByMemberAsync(accountId, cancellationToken).ConfigureAwait(false) is not null)
		{
			return Result.Failure<CarShareCodeResponse>(CarShareErrors.MemberCannotShare, ResultExceptionType.Conflict);
		}

		var code = ShareCode.New();
		var share = await shares.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (share is null)
		{
			share = CarShare.Offer(accountId, ShareCode.Hash(code), clock.GetUtcNow());
			await shares.AddAsync(share, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			var replaced = share.ReplaceCode(ShareCode.Hash(code), clock.GetUtcNow());
			if (replaced.IsFailure)
			{
				return Result.Failure<CarShareCodeResponse>(replaced.Error, ResultExceptionType.Conflict);
			}

			await shares.UpdateAsync(share, cancellationToken).ConfigureAwait(false);
		}

		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure
			? Result.Failure<CarShareCodeResponse>(save.Error, save.ResultExceptionType)
			: new CarShareCodeResponse(code, share.CodeExpiresAt!.Value);
	}
	#endregion
}
