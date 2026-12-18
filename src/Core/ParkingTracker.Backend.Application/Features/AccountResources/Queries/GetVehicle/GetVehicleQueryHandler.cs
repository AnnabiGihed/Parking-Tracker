using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetVehicleQuery"/> (ADR-0043): reads and decrypts the vehicle of <c>account_vehicles</c>. An account that no longer exists is
///              an authentication failure, so the old access token of an erased account stops working; an account without a vehicle is a
///              not-found; a vehicle that cannot be read is a failure that tells the caller nothing of the cause.
/// </summary>
public sealed class GetVehicleQueryHandler : IQueryHandler<GetVehicleQuery, ResourceRead<ProfileVehicleSection>>
{
	#region Fields
	/// <summary>
	/// The vehicle rows.
	/// </summary>
	private readonly ResourceStore<AccountVehicle> vehicles;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetVehicleQueryHandler"/> class.
	/// </summary>
	/// <param name="vehicles">The vehicle rows.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetVehicleQueryHandler(ResourceStore<AccountVehicle> vehicles)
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

		var row = await vehicles.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			return Result.Failure<ResourceRead<ProfileVehicleSection>>(AccountResourceErrors.NotFound, ResultExceptionType.NotFound);
		}

		var opened = vehicles.Open<ProfileVehicleSection>(account.Value, row);
		return opened.IsFailure
			? Result.Failure<ResourceRead<ProfileVehicleSection>>(opened.Error)
			: new ResourceRead<ProfileVehicleSection>(opened.Value, row.Revision);
	}
	#endregion
}
