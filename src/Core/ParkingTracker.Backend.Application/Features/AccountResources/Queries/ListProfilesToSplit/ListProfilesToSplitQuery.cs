using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.ListProfilesToSplit;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the accounts whose profile still has to be moved into the account resources (ADR-0043): split, or with a payload that holds a vehicle not copied yet.
/// </summary>
/// <param name="Limit">The most accounts to return.</param>
public sealed record ListProfilesToSplitQuery(int Limit) : IQuery<IReadOnlyList<Guid>>;
