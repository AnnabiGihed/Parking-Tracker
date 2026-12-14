using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.ListProfilesToReduce;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the accounts whose kept profile payload is due to be reduced to the vehicle (ADR-0043): split more than 30 days
///              ago and not reduced since.
/// </summary>
/// <param name="Limit">The most accounts to return.</param>
public sealed record ListProfilesToReduceQuery(int Limit) : IQuery<IReadOnlyList<Guid>>;
