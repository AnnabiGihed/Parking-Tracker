using ParkingTracker.Backend.Application.Features.AccountResources.Services;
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
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveParkingSessionCommandHandler"/> class.
	/// </summary>
	/// <param name="sessions">The parking session rows.</param>
	/// <param name="spaces">Takes, keeps and frees the occupied space of the car.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SaveParkingSessionCommandHandler(ResourceStore<AccountParkingSession> sessions, IOccupiedSpaceClaims spaces)
	{
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(spaces);
		this.sessions = sessions;
		this.spaces = spaces;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRevision>> Handle(SaveParkingSessionCommand request, CancellationToken cancellationToken)
	{
		using var entry = await spaces.EnterAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		var account = await sessions.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRevision>(account.Error, account.ResultExceptionType);
		}

		var existing = await sessions.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		var claimId = await spaces.HoldAsync(account.Value, request.Session, existing, cancellationToken).ConfigureAwait(false);
		var staged = await sessions.StageWriteAsync(account.Value, existing, request.Condition, EncryptedAccountResource.DocumentSchemaVersion, StoredParkingSession.Create(request.Session, claimId), cancellationToken).ConfigureAwait(false);
		if (staged.IsFailure)
		{
			return Result.Failure<ResourceRevision>(staged.Error, staged.ResultExceptionType);
		}

		var save = await sessions.SaveAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<ResourceRevision>(save.Error, save.ResultExceptionType) : new ResourceRevision(staged.Value);
	}
	#endregion
}
