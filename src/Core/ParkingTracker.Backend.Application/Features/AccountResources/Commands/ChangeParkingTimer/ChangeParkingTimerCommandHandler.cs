using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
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

	/// <summary>
	/// Holds the car the account works on.
	/// </summary>
	private readonly CarSessionAccess cars;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangeParkingTimerCommandHandler"/> class.
	/// </summary>
	/// <param name="sessions">The parking session rows.</param>
	/// <param name="cars">Holds the car the account works on.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ChangeParkingTimerCommandHandler(ResourceStore<AccountParkingSession> sessions, CarSessionAccess cars)
	{
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(cars);
		this.sessions = sessions;
		this.cars = cars;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRevision>> Handle(ChangeParkingTimerCommand request, CancellationToken cancellationToken)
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

		var row = await sessions.FindAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.SessionNotFound, ResultExceptionType.NotFound);
		}

		var expected = access.ToRowRevision(request.ExpectedRevision);
		if (row.Revision != expected)
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict);
		}

		var opened = sessions.Open<StoredParkingSession>(access.CarAccountId, row);
		if (opened.IsFailure)
		{
			return Result.Failure<ResourceRevision>(opened.Error);
		}

		if (request.Timer is { } timer && timer.End <= opened.Value.ParkedAt)
		{
			return Result.Failure<ResourceRevision>(AccountResourceErrors.TimerNotAfterParked, ResultExceptionType.ValidationError);
		}

		var staged = await sessions.StageWriteAsync(access.CarAccountId, row, ResourceWriteCondition.ForRevision(expected), EncryptedAccountResource.DocumentSchemaVersion, opened.Value with { Timer = request.Timer }, cancellationToken).ConfigureAwait(false);
		if (staged.IsFailure)
		{
			return Result.Failure<ResourceRevision>(staged.Error, staged.ResultExceptionType);
		}

		var save = await sessions.SaveAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<ResourceRevision>(save.Error, save.ResultExceptionType) : new ResourceRevision(access.ToSeenRevision(staged.Value));
	}
	#endregion
}
