using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SaveParkingSessionCommand"/> (ADR-0043): stores the parked car with its timer under the revision the row
///              will have. The write must be based on what is stored: a create over an existing session and a replacement at another
///              revision are precondition failures, and so is a save that loses a race; the phone then reads again and writes only when
///              its parking moment is newer. The space of the car is taken, kept or freed in the same transaction (ADR-0054).
/// </summary>
public sealed class SaveParkingSessionCommandHandler : ICommandHandler<SaveParkingSessionCommand, ResourceRevision>
{
	#region Fields
	/// <summary>
	/// The parking session rows.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> sessions;

	/// <summary>
	/// Takes, keeps and frees the occupied space of the car.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces;

	/// <summary>
	/// Holds the car the account works on.
	/// </summary>
	private readonly CarSessionAccess cars;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveParkingSessionCommandHandler"/> class.
	/// </summary>
	/// <param name="sessions">The parking session rows.</param>
	/// <param name="spaces">Takes, keeps and frees the occupied space of the car.</param>
	/// <param name="cars">Holds the car the account works on.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SaveParkingSessionCommandHandler(ResourceStore<AccountParkingSession> sessions, IOccupiedSpaceClaims spaces, CarSessionAccess cars)
	{
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(cars);
		this.sessions = sessions;
		this.spaces = spaces;
		this.cars = cars;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRevision>> Handle(SaveParkingSessionCommand request, CancellationToken cancellationToken)
	{
		var entered = await cars.EnterAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (entered.IsFailure)
		{
			return Result.Failure<ResourceRevision>(entered.Error, entered.ResultExceptionType);
		}

		using var car = entered.Value;
		var access = car.Access;
		var account = await sessions.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRevision>(account.Error, account.ResultExceptionType);
		}

		var condition = request.Condition;
		if (!condition.RequiresAbsent)
		{
			var expected = access.ToRowRevision(condition.ExpectedRevision!.Value);
			if (expected < EncryptedAccountResource.FirstRevision)
			{
				return Result.Failure<ResourceRevision>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
			}

			condition = ResourceWriteCondition.ForRevision(expected);
		}

		var existing = await sessions.FindAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);

		// A shared car shows no occupied space. A member's decision is not stored: its arguments come from the member's own card.
		Guid? claimId = null;
		if (access.IsShared)
		{
			await spaces.ReleaseAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			claimId = await spaces.HoldAsync(access.CarAccountId, request.Session, existing, cancellationToken).ConfigureAwait(false);
		}

		var session = access.IsMember ? request.Session with { Decision = null } : request.Session;
		var staged = await sessions.StageWriteAsync(access.CarAccountId, existing, condition, EncryptedAccountResource.DocumentSchemaVersion, StoredParkingSession.Create(session, claimId), cancellationToken).ConfigureAwait(false);
		if (staged.IsFailure)
		{
			return Result.Failure<ResourceRevision>(staged.Error, staged.ResultExceptionType);
		}

		var save = await sessions.SaveAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<ResourceRevision>(save.Error, save.ResultExceptionType) : new ResourceRevision(access.ToSeenRevision(staged.Value));
	}
	#endregion
}
