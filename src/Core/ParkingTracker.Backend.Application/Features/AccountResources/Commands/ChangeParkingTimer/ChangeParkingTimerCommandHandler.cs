using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangeParkingTimer;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ChangeParkingTimerCommand"/> (ADR-0043): sets or removes the timer on the stored parking session. An
///              account without a session is a not-found; a stale revision and a save that loses a race are precondition failures; a timer
///              that ends at or before the parking moment is a validation failure. The rest of the session stays as it is, the claim on its occupied space included.
/// </summary>
public sealed class ChangeParkingTimerCommandHandler : ICommandHandler<ChangeParkingTimerCommand, ResourceRevision>
{
	#region Fields
	/// <summary>
	/// The parking session rows.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> sessions;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangeParkingTimerCommandHandler"/> class.
	/// </summary>
	/// <param name="sessions">The parking session rows.</param>
	/// <exception cref="ArgumentNullException"><paramref name="sessions"/> is <see langword="null"/>.</exception>
	public ChangeParkingTimerCommandHandler(ResourceStore<AccountParkingSession> sessions)
	{
		ArgumentNullException.ThrowIfNull(sessions);
		this.sessions = sessions;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRevision>> Handle(ChangeParkingTimerCommand request, CancellationToken cancellationToken)
	{
		var account = await sessions.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRevision>(account.Error, account.ResultExceptionType);
		}

		var row = await sessions.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.SessionNotFound, ResultExceptionType.NotFound);
		}

		if (row.Revision != request.ExpectedRevision)
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
		}

		var opened = sessions.Open<StoredParkingSession>(account.Value, row);
		if (opened.IsFailure)
		{
			return Result.Failure<ResourceRevision>(opened.Error);
		}

		if (request.Timer is { } timer && timer.End <= opened.Value.ParkedAt)
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.TimerNotAfterParked, ResultExceptionType.ValidationError);
		}

		var staged = await sessions.StageWriteAsync(account.Value, row, ResourceWriteCondition.ForRevision(request.ExpectedRevision), EncryptedAccountResource.DocumentSchemaVersion, opened.Value with { Timer = request.Timer }, cancellationToken).ConfigureAwait(false);
		if (staged.IsFailure)
		{
			return Result.Failure<ResourceRevision>(staged.Error, staged.ResultExceptionType);
		}

		var save = await sessions.SaveAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<ResourceRevision>(save.Error, save.ResultExceptionType) : new ResourceRevision(staged.Value);
	}
	#endregion
}
