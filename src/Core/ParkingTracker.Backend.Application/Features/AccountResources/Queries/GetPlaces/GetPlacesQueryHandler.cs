using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetPlaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetPlacesQuery"/> (ADR-0043): reads and decrypts the places. An account without a row has empty places at revision 0, not a not-found,
///              because that is the revision the first write is based on. An account that no longer exists is an authentication failure.
/// </summary>
public sealed class GetPlacesQueryHandler : IQueryHandler<GetPlacesQuery, ResourceRead<PlacesDocument>>
{
	#region Fields
	/// <summary>
	/// The places rows.
	/// </summary>
	private readonly ResourceStore<AccountPlaces> places;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetPlacesQueryHandler"/> class.
	/// </summary>
	/// <param name="places">The places rows.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetPlacesQueryHandler(ResourceStore<AccountPlaces> places)
	{
		ArgumentNullException.ThrowIfNull(places);
		this.places = places;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ResourceRead<PlacesDocument>>> Handle(GetPlacesQuery request, CancellationToken cancellationToken)
	{
		var account = await places.FindAccountAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (account.IsFailure)
		{
			return Result.Failure<ResourceRead<PlacesDocument>>(account.Error, account.ResultExceptionType);
		}

		var row = await places.FindAsync(account.Value, cancellationToken).ConfigureAwait(false);
		if (row is null)
		{
			return new ResourceRead<PlacesDocument>(StoredPlaces.Empty.Places, 0);
		}

		var opened = places.Open<StoredPlaces>(account.Value, row);
		return opened.IsFailure
			? Result.Failure<ResourceRead<PlacesDocument>>(opened.Error)
			: new ResourceRead<PlacesDocument>(opened.Value.Places, row.Revision);
	}
	#endregion
}
