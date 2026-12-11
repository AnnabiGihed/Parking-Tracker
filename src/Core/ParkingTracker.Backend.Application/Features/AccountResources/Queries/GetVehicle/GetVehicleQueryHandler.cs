using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.Profiles;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetVehicleQuery"/> (ADR-0043): splits the profile first when it still needs it, then reads the vehicle
///              of the kept payload; an account without a vehicle is a not-found. The revision is the one of the profile.
/// </summary>
public sealed class GetVehicleQueryHandler : IQueryHandler<GetVehicleQuery, ResourceRead<ProfileVehicleSection>>
{
	#region Fields
	/// <summary>
	/// The vehicle store.
	/// </summary>
	private readonly VehicleStore vehicles;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetVehicleQueryHandler"/> class.
	/// </summary>
	/// <param name="vehicles">The vehicle store.</param>
	/// <exception cref="ArgumentNullException"><paramref name="vehicles"/> is <see langword="null"/>.</exception>
	public GetVehicleQueryHandler(VehicleStore vehicles)
	{
		ArgumentNullException.ThrowIfNull(vehicles);
		this.vehicles = vehicles;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRead<ProfileVehicleSection>>> Handle(GetVehicleQuery request, CancellationToken cancellationToken)
	{
		var account = await vehicles.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRead<ProfileVehicleSection>>(account.Error, account.ResultExceptionType);
		}

		var state = await vehicles.LoadAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (state.IsFailure)
		{
			return Result.Failure<ResourceRead<ProfileVehicleSection>>(state.Error, state.ResultExceptionType);
		}

		return state.Value.Vehicle is null
			? Result.Failure<ResourceRead<ProfileVehicleSection>>(AccountResourceErrors.NotFound, ResultExceptionType.NotFound)
			: new ResourceRead<ProfileVehicleSection>(state.Value.Vehicle, state.Value.Profile!.Revision);
	}
	#endregion
}
