using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Repositories;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The repository of the shared cars on PostgreSQL (ADR-0058). Changes are staged in the context and applied by the
///              unit of work. Deleting is a hard delete.
/// </summary>
internal sealed class CarShareRepository : BaseAsyncCommandRepository<CarShare, UserAccountId>, ICarShareRepository
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareRepository"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public CarShareRepository(DbContext dbContext)
		: base(dbContext)
	{
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public override Task<CarShare?> FindByIdAsync(UserAccountId id, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		return DbContext.Set<CarShare>().FirstOrDefaultAsync(share => share.Id == id, ct);
	}

	/// <inheritdoc />
	public Task<CarShare?> FindByMemberAsync(UserAccountId memberId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(memberId);
		return DbContext.Set<CarShare>().FirstOrDefaultAsync(share => share.MemberId == memberId, cancellationToken);
	}

	/// <inheritdoc />
	public Task<CarShare?> FindByCodeHashAsync(ShareCodeHash codeHash, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(codeHash);
		return DbContext.Set<CarShare>().FirstOrDefaultAsync(share => share.CodeHash == codeHash, cancellationToken);
	}

	/// <inheritdoc />
	public async Task<CarShare?> ReadByParticipantAsync(UserAccountId accountId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		var shares = DbContext.Set<CarShare>().AsNoTracking();
		return await shares.FirstOrDefaultAsync(share => share.MemberId == accountId, cancellationToken).ConfigureAwait(false)
			?? await shares.FirstOrDefaultAsync(share => share.Id == accountId, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
