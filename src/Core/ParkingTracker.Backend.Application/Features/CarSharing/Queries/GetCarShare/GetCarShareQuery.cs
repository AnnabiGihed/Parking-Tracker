using ParkingTracker.Contracts.Features.CarSharing;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Queries.GetCarShare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads what the account has to do with a shared car.
/// </summary>
/// <param name="AccountId">The account.</param>
public sealed record GetCarShareQuery(Guid AccountId) : IQuery<CarShareResponse>;
