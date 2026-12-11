using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The set-based reads and writes of the account maintenance on PostgreSQL (ADR-0043): which profiles need a split, the
///              emptying of the kept payloads of split profiles and the deletion of forgotten parking sessions. Every statement works
///              on plain columns (the revision, the days), so none reads a document and none needs the key. The updates and deletes
///              run as one statement each, outside the unit of work.
/// </summary>
internal sealed class AccountMaintenanceStore : IAccountMaintenanceStore
{
	#region Fields
	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountMaintenanceStore"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public AccountMaintenanceStore(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IAccountMaintenanceStore Implementation
	/// <inheritdoc />
	public async Task<IReadOnlyList<UserAccountId>> ListProfilesToSplitAsync(DateOnly today, int limit, CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
		return await dbContext.Set<AccountProfile>()
			.AsNoTracking()
			.Where(profile => (profile.MovedRevision == null || profile.Revision > profile.MovedRevision) && (profile.MaintenanceFailedOn == null || profile.MaintenanceFailedOn != today))
			.OrderBy(profile => profile.MaintenanceFailedOn != null)
			.ThenBy(profile => profile.MaintenanceFailedOn)
			.ThenBy(profile => profile.UpdatedOn)
			.Select(profile => profile.Id)
			.Take(limit)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<UserAccountId>> ListProfilesToReduceAsync(DateOnly movedBefore, DateOnly today, int limit, CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
		return await dbContext.Set<AccountProfile>()
			.AsNoTracking()
			.Where(profile => profile.MovedOn != null && profile.MovedOn < movedBefore && profile.PayloadReducedOn == null && (profile.MaintenanceFailedOn == null || profile.MaintenanceFailedOn != today))
			.OrderBy(profile => profile.MaintenanceFailedOn != null)
			.ThenBy(profile => profile.MaintenanceFailedOn)
			.ThenBy(profile => profile.MovedOn)
			.Select(profile => profile.Id)
			.Take(limit)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task RecordMaintenanceFailureAsync(UserAccountId accountId, DateOnly today, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		return dbContext.Set<AccountProfile>()
			.Where(profile => profile.Id == accountId)
			.ExecuteUpdateAsync(setters => setters.SetProperty(profile => profile.MaintenanceFailedOn, today), cancellationToken);
	}

	/// <inheritdoc />
	public Task<int> ClearStaleParkingSessionsAsync(DateOnly writtenBefore, DateOnly today, CancellationToken cancellationToken)
	{
		return dbContext.Set<AccountParkingSession>()
			.Where(session => session.UpdatedOn < writtenBefore && session.Payload.Length > 0)
			.ExecuteUpdateAsync(
				setters => setters
					.SetProperty(session => session.Payload, Array.Empty<byte>())
					.SetProperty(session => session.Revision, session => session.Revision + 1)
					.SetProperty(session => session.UpdatedOn, today),
				cancellationToken);
	}
	#endregion
}
