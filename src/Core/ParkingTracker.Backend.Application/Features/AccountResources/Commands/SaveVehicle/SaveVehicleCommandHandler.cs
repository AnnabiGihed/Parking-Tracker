using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SaveVehicleCommand"/> (ADR-0043): the work is the vehicle store's, which splits the profile first and
///              keeps the vehicle in the payload of the profile.
/// </summary>
public sealed class SaveVehicleCommandHandler : ICommandHandler<SaveVehicleCommand, ResourceRevision>
{
	#region Fields
	/// <summary>
	/// The vehicle store.
	/// </summary>
	private readonly VehicleStore vehicles;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveVehicleCommandHandler"/> class.
	/// </summary>
	/// <param name="vehicles">The vehicle store.</param>
	/// <exception cref="ArgumentNullException"><paramref name="vehicles"/> is <see langword="null"/>.</exception>
	public SaveVehicleCommandHandler(VehicleStore vehicles)
	{
		ArgumentNullException.ThrowIfNull(vehicles);
		this.vehicles = vehicles;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRevision>> Handle(SaveVehicleCommand request, CancellationToken cancellationToken)
	{
		var account = await vehicles.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRevision>(account.Error, account.ResultExceptionType);
		}

		return await vehicles.SaveAsync(account.Value, request.Vehicle, request.Condition, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
