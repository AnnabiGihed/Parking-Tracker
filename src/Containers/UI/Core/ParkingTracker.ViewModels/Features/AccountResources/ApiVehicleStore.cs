using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.AccountResources.Services;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IVehicleStore"/> of the phone once the server holds the account resources (ADR-0043): the own vehicle comes from
///              <c>/me/vehicle</c> and is held in memory only. A save is checked as a <see cref="VehicleDetails"/> first, then replaces the resource
///              with <c>If-Match</c> (or creates it with <c>If-None-Match: *</c>); a stale revision reads the vehicle again and repeats the write once.
///              Without a network the change is refused with <c>Account.Offline.NotSaved</c>.
/// </summary>
internal sealed class ApiVehicleStore : IVehicleStore, IDisposable
{
	#region Fields
	/// <summary>
	/// The port of the vehicle.
	/// </summary>
	private readonly IVehicleClient client;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Tells this store that the data of the account was reset (sign-out or deletion).
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// The copy in memory.
	/// </summary>
	private readonly ResourceSlot<ProfileVehicleSection> slot = new();

	/// <summary>
	/// Lets one write at a time run.
	/// </summary>
	private readonly SemaphoreSlim gate = new(1, 1);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiVehicleStore"/> class.
	/// </summary>
	/// <param name="client">The port of the vehicle.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="resetNotice">Tells this store that the data of the account was reset.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ApiVehicleStore(IVehicleClient client, TimeProvider clock, AccountDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.client = client;
		this.clock = clock;
		this.resetNotice = resetNotice;
		resetNotice.DataReset += OnReset;
	}
	#endregion

	#region IVehicleStore Implementation
	/// <inheritdoc />
	public async Task<VehicleDetails?> GetAsync(CancellationToken cancellationToken = default)
	{
		var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
		if (loaded.IsFailure)
		{
			var shown = AccountFailures.NotLoaded(loaded.Error);
			throw new SavedDataUnreadableException(shown?.Message ?? SavedDataUnreadableException.VehicleMessage, shown?.Code ?? loaded.Error.Code, isTemporary: true);
		}

		if (slot.Value is not { } section)
		{
			return null;
		}

		var details = ProfileMapping.ToVehicleDetails(section);
		return details.IsFailure
			? throw new SavedDataUnreadableException(SavedDataUnreadableException.VehicleMessage, details.Error.Code, isTemporary: false)
			: details.Value;
	}

	/// <inheritdoc />
	public async Task<Result> SaveAsync(VehicleDetails details, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(details);
		var section = ProfileMapping.ToVehicleSection(details, null)!;
		return await WriteAsync(
			(revision, token) => client.PutAsync(section, revision, token),
			isDelete: false,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task RemoveAsync(CancellationToken cancellationToken = default)
	{
		var removed = await WriteAsync(
			(revision, token) => client.DeleteAsync(revision ?? 0, token),
			isDelete: true,
			cancellationToken).ConfigureAwait(false);
		if (removed.IsFailure)
		{
			throw new InvalidOperationException(removed.Error.Message);
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		resetNotice.DataReset -= OnReset;
		gate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Forgets the copy, after the data of the account was reset.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">Not used.</param>
	private void OnReset(object? sender, EventArgs e) => slot.Forget();

	/// <summary>
	/// Loads the vehicle from memory or from the server.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the section (<see langword="null"/> for none), or the failure.</returns>
	private Task<Result> LoadAsync(CancellationToken cancellationToken)
	{
		return slot.LoadAsync(revision => client.GetAsync(revision, cancellationToken), section => section, clock.GetUtcNow());
	}

	/// <summary>
	/// Sends a write with the revision the phone holds and repeats it once on a stale revision.
	/// </summary>
	/// <param name="send">Sends the write with the revision, or <see langword="null"/> when the server holds none.</param>
	/// <param name="isDelete">Whether the write removes the vehicle; deleting what the server does not hold is done.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the outcome; a failure carries the message to show.</returns>
	private async Task<Result> WriteAsync(Func<long?, CancellationToken, Task<Result<ResourceWrite>>> send, bool isDelete, CancellationToken cancellationToken)
	{
		await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			for (var attempt = 0; attempt < 2; attempt++)
			{
				var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
				if (loaded.IsFailure)
				{
					return Failed(loaded.Error);
				}

				if (isDelete && slot.Revision is null)
				{
					return Result.Success();
				}

				var sent = await send(slot.Revision, cancellationToken).ConfigureAwait(false);
				if (sent.IsFailure)
				{
					return Failed(sent.Error);
				}

				switch (sent.Value.Outcome)
				{
					case ResourceWriteOutcome.Saved:
						slot.Forget();
						return Result.Success();
					case ResourceWriteOutcome.Stale:
						slot.Forget();
						continue;
					default:
						return Result.Failure(AccountErrors.Refused());
				}
			}

			return Result.Failure(AccountErrors.Server());
		}
		finally
		{
			_ = gate.Release();
		}
	}

	/// <summary>
	/// Turns a failure of the server or the network into the result the screen shows: no connection means "not saved".
	/// </summary>
	/// <param name="error">The failure.</param>
	/// <returns>The failed result.</returns>
	private static Result Failed(Error error)
	{
		return Result.Failure(AccountFailures.NotSaved(error));
	}
	#endregion
}
