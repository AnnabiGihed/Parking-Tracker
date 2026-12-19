using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads, from the accounts and their preferences, what spot availability needs: the consent and the creation day of one account,
///              and how many consenting accounts were seen lately. It only reads, and it never reads a segment: an account is never
///              looked up next to one.
/// </summary>
internal sealed class AvailabilityAccountReader : IAvailabilityAccountReader
{
	#region Fields
	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityAccountReader"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public AvailabilityAccountReader(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IAvailabilityAccountReader Implementation
	/// <inheritdoc />
	public async Task<AvailabilityContributor?> FindContributorAsync(Guid accountId, CancellationToken cancellationToken)
	{
		var id = new UserAccountId(accountId);
		var found = await (
			from account in dbContext.Set<UserAccount>().AsNoTracking()
			where account.Id == id
			join preferences in dbContext.Set<AccountPreferences>().AsNoTracking() on account.Id equals preferences.Id into joined
			from preferences in joined.DefaultIfEmpty()
			select new { account.CreatedOn, Shares = preferences != null && preferences.ShareAvailability })
			.FirstOrDefaultAsync(cancellationToken)
			.ConfigureAwait(false);
		return found is null ? null : new AvailabilityContributor(found.Shares, found.CreatedOn);
	}

	/// <inheritdoc />
	public async Task<int> CountOptedInSeenSinceAsync(DateOnly since, CancellationToken cancellationToken)
	{
		return await (
			from preferences in dbContext.Set<AccountPreferences>().AsNoTracking()
			where preferences.ShareAvailability
			join account in dbContext.Set<UserAccount>().AsNoTracking() on preferences.Id equals account.Id
			where account.LastSeenOn >= since
			select preferences.Id)
			.CountAsync(cancellationToken)
			.ConfigureAwait(false);
	}
	#endregion
}
