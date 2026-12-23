using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Queries.GetPreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetPreferencesQuery"/> (ADR-0044): reads the stored preferences of the account (the language,
///              the colour scheme, the navigation app, the map layers and the consents to share spot availability and the exact space). An account without preferences answers a response with
///              no language, not a not-found, because that is the normal state of an account that never chose. An account that no
///              longer exists is an authentication failure, like in <c>GetMe</c>, so the old access token of an erased account
///              stops working.
/// </summary>
public sealed class GetPreferencesQueryHandler : IQueryHandler<GetPreferencesQuery, GetPreferencesResponse>
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IAccountPreferencesRepository preferences;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetPreferencesQueryHandler"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="preferences">The preferences.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetPreferencesQueryHandler(IUserAccountRepository accounts, IAccountPreferencesRepository preferences)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(preferences);
		this.accounts = accounts;
		this.preferences = preferences;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<GetPreferencesResponse>> Handle(GetPreferencesQuery request, CancellationToken cancellationToken)
	{
		if (request.AccountId == Guid.Empty)
		{
			return Result.Failure<GetPreferencesResponse>(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var account = await accounts.FindByIdAsync(new UserAccountId(request.AccountId), cancellationToken).ConfigureAwait(false);
		if (account is null)
		{
			return Result.Failure<GetPreferencesResponse>(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var stored = await preferences.FindByIdAsync(account.Id, cancellationToken).ConfigureAwait(false);
		if (stored is null)
		{
			return new GetPreferencesResponse(null);
		}

		var layers = stored.MapLayers;
		var layersDocument = layers is null ? null : new MapLayersDocument(layers.Streets, layers.Spaces, layers.Works, layers.CarParks, layers.Chargers);
		return new GetPreferencesResponse(stored.Language?.Code, stored.Appearance?.ToString(), stored.NavigationApp?.ToString(), layersDocument, stored.ShareAvailability, stored.AvailabilityNoticeVersion, stored.ShareAvailabilitySince, stored.ShowAvailabilityLayer, stored.ShareOccupiedSpace, stored.OccupiedSpaceNoticeVersion, stored.ShareOccupiedSpaceSince);
	}
	#endregion
}
