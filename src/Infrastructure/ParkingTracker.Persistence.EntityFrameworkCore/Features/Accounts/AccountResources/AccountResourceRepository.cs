using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Repositories;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The repository of the encrypted rows of one account resource on PostgreSQL (ADR-0043). A row is read by the identifier
///              of its account. Changes are staged in the context and applied by the unit of work; the revision is the concurrency token,
///              so a row that was replaced since it was read fails the save. Deleting is a hard delete.
/// </summary>
/// <typeparam name="TResource">The resource the rows hold.</typeparam>
internal sealed class AccountResourceRepository<TResource> : BaseAsyncCommandRepository<TResource, UserAccountId>, IAccountResourceRepository<TResource>
	where TResource : EncryptedAccountResource
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountResourceRepository{TResource}"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public AccountResourceRepository(DbContext dbContext)
		: base(dbContext)
	{
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public override Task<TResource?> FindByIdAsync(UserAccountId id, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		return DbContext.Set<TResource>().FirstOrDefaultAsync(resource => resource.Id == id, ct);
	}

	/// <inheritdoc />
	public Task<TResource?> ReadByIdAsync(UserAccountId accountId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		return DbContext.Set<TResource>().AsNoTracking().FirstOrDefaultAsync(resource => resource.Id == accountId, cancellationToken);
	}
	#endregion
}
