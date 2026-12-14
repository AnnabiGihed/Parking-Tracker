using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.Profiles;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveVehicle;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to store the vehicle of the own account (ADR-0043), creating it or replacing it at the revision the caller read.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="Vehicle">The vehicle, validated before it is stored.</param>
/// <param name="Condition">Create the vehicle, or replace one named revision.</param>
public sealed record SaveVehicleCommand(Guid AccountId, ProfileVehicleSection Vehicle, ResourceWriteCondition Condition) : ICommand<ResourceRevision>;
