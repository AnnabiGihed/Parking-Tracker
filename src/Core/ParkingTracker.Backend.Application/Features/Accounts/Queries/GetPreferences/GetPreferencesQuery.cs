using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Accounts.Queries.GetPreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the preferences of the own account of the signed-in user.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
public sealed record GetPreferencesQuery(Guid AccountId) : IQuery<GetPreferencesResponse>;
