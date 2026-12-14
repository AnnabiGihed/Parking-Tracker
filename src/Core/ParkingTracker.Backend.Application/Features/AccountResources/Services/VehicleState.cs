using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the kept payload of the profile holds of the vehicle (ADR-0043): the profile row, the document of its payload and the
///              vehicle in it. A <see cref="Pivot.Framework.Domain.Shared.Result"/> cannot carry <see langword="null"/>, so the three are
///              wrapped, each <see langword="null"/> when there is none.
/// </summary>
/// <param name="Profile">The profile row, or <see langword="null"/> when the account has none.</param>
/// <param name="Document">The document of the payload, or <see langword="null"/> when there is no payload.</param>
/// <param name="Vehicle">The vehicle in the document, or <see langword="null"/> when there is none.</param>
/// <param name="IsDamaged"><see langword="true"/> when the payload is damaged for good and was read as no document.</param>
public sealed record VehicleState(AccountProfile? Profile, ProfileDocument? Document, ProfileVehicleSection? Vehicle, bool IsDamaged = false);
