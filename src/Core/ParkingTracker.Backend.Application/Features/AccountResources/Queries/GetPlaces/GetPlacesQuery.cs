using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetPlaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the saved places of the own account (ADR-0043).
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
public sealed record GetPlacesQuery(Guid AccountId) : IQuery<ResourceRead<PlacesDocument>>;
