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
	#region Methods
	/// <summary>
	/// Reads the row of an account as it is in the database now, without tracking it. <c>FindByIdAsync</c> tracks: a second call of
	/// one request gives the row of the first call again, so it cannot see a change another request saved meanwhile.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The row, tombstones included, or <see langword="null"/>; changes to it are never saved.</returns>
	Task<TResource?> ReadByIdAsync(UserAccountId accountId, CancellationToken cancellationToken = default);
	#endregion
}
