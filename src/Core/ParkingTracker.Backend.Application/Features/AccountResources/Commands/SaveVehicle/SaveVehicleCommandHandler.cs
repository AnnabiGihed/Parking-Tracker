using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SaveVehicleCommand"/> (ADR-0043): moves the profile of the account first when it still needs it, so a
///              vehicle of the old profile is not lost under the new write, then stores the vehicle in <c>account_vehicles</c> under the
///              revision the row will have. The write must be based on what is stored: a create over an existing vehicle and a
///              replacement at another revision are precondition failures, and so is a save that loses a race.
/// </summary>
public sealed class SaveVehicleCommandHandler : ICommandHandler<SaveVehicleCommand, ResourceRevision>
{
	#region Fields
	/// <summary>
	/// The vehicle rows.
	/// </summary>
	private readonly ResourceStore<AccountVehicle> vehicles;

	/// <summary>
	/// Moves the profile of the account into its resources on first access.
	/// </summary>
	private readonly ProfileSplitter splitter;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SaveVehicleCommandHandler"/> class.
	/// </summary>
	/// <param name="vehicles">The vehicle rows.</param>
	/// <param name="splitter">Moves the profile of the account into its resources on first access.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SaveVehicleCommandHandler(ResourceStore<AccountVehicle> vehicles, ProfileSplitter splitter)
	{
		ArgumentNullException.ThrowIfNull(vehicles);
		ArgumentNullException.ThrowIfNull(splitter);
		this.vehicles = vehicles;
		this.splitter = splitter;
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

		var split = await splitter.SplitAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (split.IsFailure)
		{
			return Result.Failure<ResourceRevision>(split.Error, split.ResultExceptionType);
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
}
