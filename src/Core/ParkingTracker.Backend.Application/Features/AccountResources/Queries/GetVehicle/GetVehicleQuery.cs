using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.Profiles;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the vehicle of the own account (ADR-0043).
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
public sealed record GetVehicleQuery(Guid AccountId) : IQuery<ResourceRead<ProfileVehicleSection>>;
