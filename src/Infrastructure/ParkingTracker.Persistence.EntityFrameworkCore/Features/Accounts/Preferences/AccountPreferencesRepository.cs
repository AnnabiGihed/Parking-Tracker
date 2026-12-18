using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Repositories;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Preferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The repository of the account preferences on PostgreSQL. Preferences are read by the identifier of their account.
///              Changes are staged in the context and applied by the unit of work. Deleting is a hard delete.
/// </summary>
internal sealed class AccountPreferencesRepository : BaseAsyncCommandRepository<AccountPreferences, UserAccountId>, IAccountPreferencesRepository
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPreferencesRepository"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public AccountPreferencesRepository(DbContext dbContext)
		: base(dbContext)
	{
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public override Task<AccountPreferences?> FindByIdAsync(UserAccountId id, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(id);
		return DbContext.Set<AccountPreferences>().FirstOrDefaultAsync(preferences => preferences.Id == id, ct);
	}
	#endregion
}
