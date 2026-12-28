using System.Globalization;
using System.Security.Cryptography;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Commands.JoinCarShare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Lets a second account in with a code (ADR-0058). It holds the gate of the shares over every check and the save, so that
///              no chain of shares can form. The code is checked first, so that a wrong one never makes the driver delete a car. The
///              owner's occupied space is freed, because a shared car shows none.
/// </summary>
public sealed class JoinCarShareCommandHandler : ICommandHandler<JoinCarShareCommand, CarShareResponse>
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
	/// The parked cars.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> sessions;

	/// <summary>
	/// Holds the gate of each car and frees its occupied space.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces;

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
	/// Initializes a new instance of the <see cref="JoinCarShareCommandHandler"/> class.
	/// </summary>
	/// <param name="shares">The shares.</param>
	/// <param name="settings">The setting of the shared car.</param>
	/// <param name="gate">The gate of the shares.</param>
	/// <param name="sessions">The parked cars.</param>
	/// <param name="spaces">Holds the gate of each car and frees its occupied space.</param>
	/// <param name="unitOfWork">Saves the change.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public JoinCarShareCommandHandler(ICarShareRepository shares, ICarSharingSettings settings, CarShareGate gate, ResourceStore<AccountParkingSession> sessions, IOccupiedSpaceClaims spaces, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(shares);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(gate);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.shares = shares;
		this.settings = settings;
		this.gate = gate;
		this.sessions = sessions;
		this.spaces = spaces;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CarShareResponse>> Handle(JoinCarShareCommand request, CancellationToken cancellationToken)
	{
		if (!settings.Enabled)
		{
			return Result.Failure<CarShareResponse>(CarShareErrors.SwitchedOff, ResultExceptionType.NotFound);
		}

		var accountId = new UserAccountId(request.AccountId);
		using var entry = await gate.EnterAsync(cancellationToken).ConfigureAwait(false);
		var share = await shares.FindByCodeHashAsync(ShareCode.Hash(request.Code), cancellationToken).ConfigureAwait(false);
		if (share is null || !share.HasOpenCode(clock.GetUtcNow()))
		{
			return Result.Failure<CarShareResponse>(CarShareErrors.CodeInvalid, ResultExceptionType.NotFound);
		}

		// Both cars are held, so that no save of either is under way while the own car is looked for.
		using var cars = await spaces.EnterAsync(share.Id.Value, accountId.Value, cancellationToken).ConfigureAwait(false);
		var refusal = await RefuseAsync(accountId, share, cancellationToken).ConfigureAwait(false);
		if (refusal is not null)
		{
			return Result.Failure<CarShareResponse>(refusal, ResultExceptionType.Conflict);
		}

		var revisionBase = RandomNumberGenerator.GetInt32(1, int.MaxValue) * CarShare.RevisionBaseStep;
		var joined = share.Join(accountId, revisionBase, clock.GetUtcNow());
		if (joined.IsFailure)
		{
			return Result.Failure<CarShareResponse>(joined.Error, ResultExceptionType.NotFound);
		}

		await shares.UpdateAsync(share, cancellationToken).ConfigureAwait(false);

		// A code of the joining account's own car would let somebody join a member.
		if (await shares.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is { } offered)
		{
			await shares.DeleteAsync(offered, cancellationToken).ConfigureAwait(false);
		}

		await spaces.ReleaseAsync(share.Id, cancellationToken).ConfigureAwait(false);
		var save = await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		if (save.IsFailure)
		{
			return save.ResultExceptionType == ResultExceptionType.Conflict
				? Result.Failure<CarShareResponse>(CarShareErrors.CodeInvalid, ResultExceptionType.NotFound)
				: Result.Failure<CarShareResponse>(save.Error, save.ResultExceptionType);
		}

		return new CarShareResponse(CarShareRoles.Member, share.JoinedOn, null, share.RevisionBase?.ToString(CultureInfo.InvariantCulture));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds why an account may not join a car.
	/// </summary>
	/// <param name="accountId">The joining account.</param>
	/// <param name="share">The share of the code.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the error, or <see langword="null"/> when it may join.</returns>
	private async Task<Error?> RefuseAsync(UserAccountId accountId, CarShare share, CancellationToken cancellationToken)
	{
		if (share.Id == accountId)
		{
			return CarShareErrors.OwnCode;
		}

		if (await shares.FindByMemberAsync(accountId, cancellationToken).ConfigureAwait(false) is not null)
		{
			return CarShareErrors.AlreadyMember;
		}

		var own = await shares.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (own?.MemberId is not null)
		{
			return CarShareErrors.OwnerCannotJoin;
		}

		return await sessions.FindAsync(accountId, cancellationToken).ConfigureAwait(false) is null ? null : CarShareErrors.CarStillSaved;
	}
	#endregion
}
