using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.EndSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Handles <see cref="EndSessionCommand"/> (architecture 5.5): revokes the family of the device session of the caller, so
///              its refresh tokens stop working. It is idempotent: an account or a family that is gone is a success, because the
///              goal, no usable session on that device, holds. Access tokens issued before stay valid until they expire.
///              The occupied space of the account is freed too (ADR-0054): a phone that is signed out can no longer tell that the car left.
/// </summary>
public sealed class EndSessionCommandHandler : ICommandHandler<EndSessionCommand>
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// Frees the occupied space of the account.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces;

	/// <summary>
	/// Saves the revocation.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="EndSessionCommandHandler"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="spaces">Frees the occupied space of the account.</param>
	/// <param name="unitOfWork">Saves the revocation.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public EndSessionCommandHandler(IUserAccountRepository accounts, IOccupiedSpaceClaims spaces, IUnitOfWork unitOfWork)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		this.accounts = accounts;
		this.spaces = spaces;
		this.unitOfWork = unitOfWork;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(EndSessionCommand request, CancellationToken cancellationToken)
	{
		using var entry = await spaces.EnterAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		var account = await accounts.FindByIdAsync(new UserAccountId(request.AccountId), cancellationToken).ConfigureAwait(false);
		if (account is null || account.EndFamily(request.FamilyId).IsFailure)
		{
			return Result.Success();
		}

		await spaces.ReleaseAsync(account.Id, cancellationToken).ConfigureAwait(false);
		return await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
