using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.Vehicles.Errors;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Makes;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SaveVehicleCommand"/> (ADR-0043): stores the vehicle in <c>account_vehicles</c> under the
///              revision the row will have. The write must be based on what is stored: a create over an existing vehicle and a
///              replacement at another revision are precondition failures, and so is a save that loses a race. The make must be a
///              code of the published vehicle makes (reference data, ADR-0042) or <see cref="VehicleMakes.Other"/>; any other code is
///              refused as a validation failure before anything is read from the store, so the domain holds no list of makes.
/// </summary>
public sealed class SaveVehicleCommandHandler : ICommandHandler<SaveVehicleCommand, ResourceRevision>
{
	#region Fields
	/// <summary>
	/// The vehicle rows.
	/// </summary>
	private readonly ResourceStore<AccountVehicle> vehicles;

	/// <summary>
	/// Reads the published vehicle makes.
	/// </summary>
	private readonly IPublishedDataReader published;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveVehicleCommandHandler"/> class.
	/// </summary>
	/// <param name="vehicles">The vehicle rows.</param>
	/// <param name="published">Reads the published vehicle makes.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SaveVehicleCommandHandler(ResourceStore<AccountVehicle> vehicles, IPublishedDataReader published)
	{
		ArgumentNullException.ThrowIfNull(vehicles);
		ArgumentNullException.ThrowIfNull(published);
		this.vehicles = vehicles;
		this.published = published;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRevision>> Handle(SaveVehicleCommand request, CancellationToken cancellationToken)
	{
		if (!await IsKnownMakeAsync(request.Vehicle.Make, cancellationToken).ConfigureAwait(false))
		{
			return Result.Failure<ResourceRevision>(VehicleErrors.MakeUnknown, ResultExceptionType.ValidationError);
		}

		var account = await vehicles.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRevision>(account.Error, account.ResultExceptionType);
		}

		var existing = await vehicles.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		var staged = await vehicles.StageWriteAsync(account.Value, existing, request.Condition, EncryptedAccountResource.DocumentSchemaVersion, request.Vehicle, cancellationToken).ConfigureAwait(false);
		if (staged.IsFailure)
		{
			return Result.Failure<ResourceRevision>(staged.Error, staged.ResultExceptionType);
		}

		var save = await vehicles.SaveAsync(cancellationToken).ConfigureAwait(false);
		return save.IsFailure ? Result.Failure<ResourceRevision>(save.Error, save.ResultExceptionType) : new ResourceRevision(staged.Value);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a make code may be stored: <see cref="VehicleMakes.Other"/>, or a code of the published vehicle makes. Nothing
	/// published means no code but Other is known, so the save is refused rather than stored unchecked.
	/// </summary>
	/// <param name="code">The make code of the vehicle.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns><see langword="true"/> when the code may be stored.</returns>
	private async Task<bool> IsKnownMakeAsync(string code, CancellationToken cancellationToken)
	{
		if (string.Equals(code, VehicleMakes.Other, StringComparison.Ordinal))
		{
			return true;
		}

		var makes = await published.ReadVehicleMakesAsync(new DataQuery(AreaCode.Region), cancellationToken).ConfigureAwait(false);
		return makes.Rows.Any(make => string.Equals(make.Code, code, StringComparison.Ordinal));
	}
	#endregion
}
