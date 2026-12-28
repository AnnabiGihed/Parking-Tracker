using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="DeleteParkingSessionCommand"/> (ADR-0043): deletes the parking session when it is at the revision the caller names.
///              An account without one is a not-found; a stale revision, and a save that loses a race, are precondition failures. The
///              row is deleted for good: nothing keeps a history. The occupied space of the car is freed in the same transaction (ADR-0054).
/// </summary>
public sealed class DeleteParkingSessionCommandHandler : ICommandHandler<DeleteParkingSessionCommand>
{
	#region Fields
	/// <summary>
	/// The rows of the resource.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> rows;

	/// <summary>
	/// Frees the occupied space of the car.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces;

	/// <summary>
	/// Holds the car the account works on.
	/// </summary>
	private readonly CarSessionAccess cars;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeleteParkingSessionCommandHandler"/> class.
	/// </summary>
	/// <param name="rows">The rows of the resource.</param>
	/// <param name="spaces">Frees the occupied space of the car.</param>
	/// <param name="cars">Holds the car the account works on.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DeleteParkingSessionCommandHandler(ResourceStore<AccountParkingSession> rows, IOccupiedSpaceClaims spaces, CarSessionAccess cars)
	{
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(cars);
		this.rows = rows;
		this.spaces = spaces;
		this.cars = cars;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(DeleteParkingSessionCommand request, CancellationToken cancellationToken)
	{
		var entered = await cars.EnterAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (entered.IsFailure)
		{
			return Result.Failure(entered.Error, entered.ResultExceptionType);
		}

		using var car = entered.Value;
		var access = car.Access;
		var account = await rows.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure(account.Error, account.ResultExceptionType);
		}

		var existing = await rows.FindAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);

		// The space is freed before the row becomes a tombstone, because the row holds the identifier of the claim.
		await spaces.ReleaseAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);
		var staged = await rows.StageDeleteAsync(existing, access.ToRowRevision(request.ExpectedRevision), cancellationToken).ConfigureAwait(false);
		return staged.IsFailure ? staged : await rows.SaveAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
