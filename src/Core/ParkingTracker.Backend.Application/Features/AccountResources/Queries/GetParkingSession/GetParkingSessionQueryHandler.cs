using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetParkingSession;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetParkingSessionQuery"/> (ADR-0043): reads and decrypts the parked car of the account. An account
///              without a parking session is a not-found, because the phone tells "no car parked" from it; a session that cannot be read is
///              a failure that tells the caller nothing of the cause. An account that no longer exists is an authentication failure.
/// </summary>
public sealed class GetParkingSessionQueryHandler : IQueryHandler<GetParkingSessionQuery, ResourceRead<ParkingSessionDocument>>
{
	#region Fields
	/// <summary>
	/// The parking session rows.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> sessions;

	/// <summary>
	/// Holds the car the account works on.
	/// </summary>
	private readonly CarSessionAccess cars;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetParkingSessionQueryHandler"/> class.
	/// </summary>
	/// <param name="sessions">The parking session rows.</param>
	/// <param name="cars">Holds the car the account works on.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetParkingSessionQueryHandler(ResourceStore<AccountParkingSession> sessions, CarSessionAccess cars)
	{
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(cars);
		this.sessions = sessions;
		this.cars = cars;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRead<ParkingSessionDocument>>> Handle(GetParkingSessionQuery request, CancellationToken cancellationToken)
	{
		var entered = await cars.EnterForReadAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (entered.IsFailure)
		{
			return Result.Failure<ResourceRead<ParkingSessionDocument>>(entered.Error, entered.ResultExceptionType);
		}

		using var car = entered.Value;
		var access = car.Access;
		var account = await sessions.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRead<ParkingSessionDocument>>(account.Error, account.ResultExceptionType);
		}

		var row = await sessions.FindAsync(access.CarAccountId, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			return Result.Failure<ResourceRead<ParkingSessionDocument>>(AccountResourceErrors.NotFound, ResultExceptionType.NotFound);
		}

		var opened = sessions.Open<ParkingSessionDocument>(access.CarAccountId, row);
		if (opened.IsFailure)
		{
			return Result.Failure<ResourceRead<ParkingSessionDocument>>(opened.Error);
		}

		// A member never gets the decision: its arguments can come from the owner's card.
		var document = access.IsMember ? opened.Value with { Decision = null } : opened.Value;
		return new ResourceRead<ParkingSessionDocument>(document, access.ToSeenRevision(row.Revision));
	}
	#endregion
}
