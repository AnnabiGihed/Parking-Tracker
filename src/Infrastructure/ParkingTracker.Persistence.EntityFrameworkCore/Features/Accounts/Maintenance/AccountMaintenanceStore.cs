using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Maintenance;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The set-based write of the account maintenance on PostgreSQL (ADR-0043): the clearing of forgotten parking sessions.
///              The statement works on plain columns (the revision, the days), so it reads no document and needs no key. It runs
///              as one statement, outside the unit of work.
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

	/// <inheritdoc />
	public Task<int> DeleteExpiredCarShareCodesAsync(DateTimeOffset now, CancellationToken cancellationToken)
	{
		return dbContext.Set<CarShare>()
			.Where(share => share.CodeExpiresAt <= now)
			.ExecuteDeleteAsync(cancellationToken);
	}
	#endregion
}
