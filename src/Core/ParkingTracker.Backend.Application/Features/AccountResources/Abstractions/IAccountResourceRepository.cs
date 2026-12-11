using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Domain.Repositories;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the encrypted rows of one account resource (the card, the places or the parking session, ADR-0043). A row has the
///              identifier of its account, so <c>FindByIdAsync</c> with the account identifier finds it. Changes are staged and applied
///              when the unit of work saves; a save that replaces a row that another save replaced meanwhile fails with a concurrency
///              error, because the revision is the concurrency token. Removing a row is a hard delete.
/// </summary>
/// <typeparam name="TResource">The resource the rows hold.</typeparam>
public interface IAccountResourceRepository<TResource> : IAsyncCommandRepository<TResource, UserAccountId>
	where TResource : EncryptedAccountResource
{
}
