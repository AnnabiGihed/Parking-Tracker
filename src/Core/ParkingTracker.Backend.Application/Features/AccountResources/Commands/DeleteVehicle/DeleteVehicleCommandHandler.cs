using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="DeleteVehicleCommand"/> (ADR-0043): deletes the
///              vehicle when it is at the revision the caller names. An account without one is a not-found; a stale revision, and a save
///              that loses a race, are precondition failures. The row stays as a tombstone with a higher revision, so a vehicle that is
///              created again never repeats a revision a client may hold.
/// </summary>
public sealed class DeleteVehicleCommandHandler : ICommandHandler<DeleteVehicleCommand>
{
	#region Fields
	/// <summary>
	/// The vehicle rows.
	/// </summary>
	private readonly ResourceStore<AccountVehicle> vehicles;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeleteVehicleCommandHandler"/> class.
	/// </summary>
	/// <param name="vehicles">The vehicle rows.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DeleteVehicleCommandHandler(ResourceStore<AccountVehicle> vehicles)
	{
		ArgumentNullException.ThrowIfNull(vehicles);
		this.vehicles = vehicles;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(DeleteVehicleCommand request, CancellationToken cancellationToken)
	{
		var account = await vehicles.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure(account.Error, account.ResultExceptionType);
		}

		var existing = await vehicles.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		var staged = await vehicles.StageDeleteAsync(existing, request.ExpectedRevision, cancellationToken).ConfigureAwait(false);
		return staged.IsFailure ? staged : await vehicles.SaveAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
