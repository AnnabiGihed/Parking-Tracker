using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="DeleteParkingSessionCommand"/> (ADR-0043): deletes the parking session when it is at the revision the caller names.
///              An account without one is a not-found; a stale revision, and a save that loses a race, are precondition failures. The
///              row is deleted for good: nothing keeps a history.
/// </summary>
public sealed class DeleteParkingSessionCommandHandler : ICommandHandler<DeleteParkingSessionCommand>
{
	#region Fields
	/// <summary>
	/// The rows of the resource.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> rows;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeleteParkingSessionCommandHandler"/> class.
	/// </summary>
	/// <param name="rows">The rows of the resource.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DeleteParkingSessionCommandHandler(ResourceStore<AccountParkingSession> rows)
	{
		ArgumentNullException.ThrowIfNull(rows);
		this.rows = rows;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(DeleteParkingSessionCommand request, CancellationToken cancellationToken)
	{
		var account = await rows.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure(account.Error, account.ResultExceptionType);
		}

		var existing = await rows.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		var staged = await rows.StageDeleteAsync(existing, request.ExpectedRevision, cancellationToken).ConfigureAwait(false);
		return staged.IsFailure ? staged : await rows.SaveAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
