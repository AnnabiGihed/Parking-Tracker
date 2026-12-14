using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="DeleteVehicleCommand"/> (ADR-0043): the work is the vehicle store's; the profile keeps the moment the
///              vehicle was cleared, so an old app that reads the composed profile sees the clear.
/// </summary>
public sealed class DeleteVehicleCommandHandler : ICommandHandler<DeleteVehicleCommand>
{
	#region Fields
	/// <summary>
	/// The vehicle store.
	/// </summary>
	private readonly VehicleStore vehicles;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeleteVehicleCommandHandler"/> class.
	/// </summary>
	/// <param name="vehicles">The vehicle store.</param>
	/// <exception cref="ArgumentNullException"><paramref name="vehicles"/> is <see langword="null"/>.</exception>
	public DeleteVehicleCommandHandler(VehicleStore vehicles)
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

		return await vehicles.DeleteAsync(account.Value, request.ExpectedRevision, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
