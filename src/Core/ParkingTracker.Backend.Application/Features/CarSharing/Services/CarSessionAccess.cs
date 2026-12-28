using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Takes the gate of the car an account works on (ADR-0058). The access is found again inside the gate, so that a share
///              that started or ended while the request waited never lets it write to a car it may no longer write to.
/// </summary>
public sealed class CarSessionAccess
{
	#region Fields
	/// <summary>
	/// Finds the car of an account.
	/// </summary>
	private readonly CarAccessResolver resolver;

	/// <summary>
	/// Holds the gate of each car.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarSessionAccess"/> class.
	/// </summary>
	/// <param name="resolver">Finds the car of an account.</param>
	/// <param name="spaces">Holds the gate of each car.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarSessionAccess(CarAccessResolver resolver, IOccupiedSpaceClaims spaces)
	{
		ArgumentNullException.ThrowIfNull(resolver);
		ArgumentNullException.ThrowIfNull(spaces);
		this.resolver = resolver;
		this.spaces = spaces;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Enters the gate of the car of an account, for a write.
	/// </summary>
	/// <param name="accountId">The calling account.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>
	/// A task with the held session; <see cref="SessionErrors.AccountUnknown"/> without an account, or
	/// <see cref="AccountResourceErrors.PreconditionFailed"/> when the share changed while the request waited.
	/// </returns>
	public async Task<Result<CarSession>> EnterAsync(Guid accountId, CancellationToken cancellationToken)
	{
		if (accountId == Guid.Empty)
		{
			return Result.Failure<CarSession>(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var held = await TryEnterAsync(new UserAccountId(accountId), cancellationToken).ConfigureAwait(false);
		return held is null
			? Result.Failure<CarSession>(AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict)
			: held;
	}

	/// <summary>
	/// Enters the gate of the car of an account, for a read, which is based on nothing and so never fails a precondition: when the
	/// share changed while it waited, it looks again until the car stays the same.
	/// </summary>
	/// <param name="accountId">The calling account.</param>
	/// <param name="cancellationToken">Cancels the waits and ends the attempts.</param>
	/// <returns>A task with the held session, or <see cref="SessionErrors.AccountUnknown"/> without an account.</returns>
	/// <exception cref="OperationCanceledException">The request was cancelled.</exception>
	public async Task<Result<CarSession>> EnterForReadAsync(Guid accountId, CancellationToken cancellationToken)
	{
		if (accountId == Guid.Empty)
		{
			return Result.Failure<CarSession>(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var caller = new UserAccountId(accountId);
		CarSession? held = null;
		while (held is null)
		{
			cancellationToken.ThrowIfCancellationRequested();
			held = await TryEnterAsync(caller, cancellationToken).ConfigureAwait(false);
		}

		return held;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Enters the gate of the car and checks that it is still the caller's car.
	/// </summary>
	/// <param name="caller">The calling account.</param>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>A task with the held session, or <see langword="null"/> when the share changed while the request waited.</returns>
	private async Task<CarSession?> TryEnterAsync(UserAccountId caller, CancellationToken cancellationToken)
	{
		var expected = await resolver.ResolveAsync(caller, cancellationToken).ConfigureAwait(false);
		var entry = await spaces.EnterAsync(expected.CarAccountId.Value, cancellationToken).ConfigureAwait(false);
		var held = false;
		try
		{
			var current = await resolver.ResolveAsync(caller, cancellationToken).ConfigureAwait(false);
			held = current == expected;
			return held ? new CarSession(current, entry) : null;
		}
		finally
		{
			if (!held)
			{
				entry.Dispose();
			}
		}
	}
	#endregion
}
