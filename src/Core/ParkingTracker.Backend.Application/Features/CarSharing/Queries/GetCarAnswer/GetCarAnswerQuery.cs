using ParkingTracker.Contracts.Features.CarSharing;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Queries.GetCarAnswer;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks whether the shared car may stand where it is, for its second person.
/// </summary>
/// <param name="AccountId">The second person's account.</param>
public sealed record GetCarAnswerQuery(Guid AccountId) : IQuery<CarAnswerResponse>;
